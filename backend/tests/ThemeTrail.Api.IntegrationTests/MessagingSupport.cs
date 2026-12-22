using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using RabbitMQ.Client;
using StackExchange.Redis;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;
using ThemeTrail.Api.Messaging;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.IntegrationTests;

/// <summary>Redis and RabbitMQ containers shared by the tests of one class.</summary>
public sealed class InfraFixture : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-alpine").WithUsername("tt").WithPassword("tt").Build();

    public string RedisConnectionString => _redis.GetConnectionString();
    public string RabbitHost => _rabbit.Hostname;
    public int RabbitPort => _rabbit.GetMappedPublicPort(5672);

    public async Task InitializeAsync() => await Task.WhenAll(_redis.StartAsync(), _rabbit.StartAsync());

    public async Task DisposeAsync()
    {
        await _redis.DisposeAsync();
        await _rabbit.DisposeAsync();
    }

    public async Task<IConnection> ConnectRabbitAsync()
        => await new ConnectionFactory { HostName = RabbitHost, Port = RabbitPort, UserName = "tt", Password = "tt" }.CreateConnectionAsync();

    public async Task FlushRedisAsync()
    {
        await using var mux = await ConnectionMultiplexer.ConnectAsync($"{RedisConnectionString},allowAdmin=true");
        await mux.GetServer(mux.GetEndPoints()[0]).FlushAllDatabasesAsync();
    }

    /// <summary>All keys currently in Redis.</summary>
    public async Task<IReadOnlyList<string>> RedisKeysAsync()
    {
        await using var mux = await ConnectionMultiplexer.ConnectAsync($"{RedisConnectionString},allowAdmin=true");
        return mux.GetServer(mux.GetEndPoints()[0]).Keys(pattern: "*").Select(k => k.ToString()).ToList();
    }

    /// <summary>Removes leftovers of earlier tests from the API queues.</summary>
    public async Task ResetApiQueuesAsync()
    {
        await using var connection = await ConnectRabbitAsync();
        foreach (var queue in new[] { MessagingTopology.CatalogUpdatedApiQueue, MessagingTopology.CatalogUpdatedApiDeadLetterQueue })
        {
            // A passive declare of a missing queue closes its channel, hence one channel per queue.
            await using var channel = await connection.CreateChannelAsync();
            try
            {
                await channel.QueuePurgeAsync(queue);
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                // Not declared yet.
            }
        }
    }

    /// <summary>Waits until the API's consumer has declared its queue and attached.</summary>
    public async Task WaitForConsumerAsync()
    {
        await using var connection = await ConnectRabbitAsync();
        await Wait.UntilAsync(async () =>
        {
            await using var probe = await connection.CreateChannelAsync();
            try
            {
                var queue = await probe.QueueDeclarePassiveAsync(MessagingTopology.CatalogUpdatedApiQueue);
                return queue.ConsumerCount > 0 ? "attached" : null;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                return null;
            }
        });
    }
}

/// <summary>API with optional Redis, RabbitMQ and admin key.</summary>
public sealed class FeatureApiFactory(string connectionString, Dictionary<string, string?> settings) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:ThemeTrailDatabase", connectionString);
        builder.UseSetting("Cors:AllowedOrigins:0", TestEnvironment.AllowedOrigin);
        foreach (var (key, value) in settings)
        {
            if (value is not null) builder.UseSetting(key, value);
        }
    }
}

/// <summary>Collects cache counters (the Meter is process wide; tests of this collection run one at a time).</summary>
public sealed class CacheMetricsRecorder : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly Dictionary<string, long> _counts = [];

    public CacheMetricsRecorder()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "ThemeTrail.Api.Cache") listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
        {
            lock (_counts) _counts[instrument.Name] = _counts.GetValueOrDefault(instrument.Name) + value;
        });
        _listener.Start();
    }

    public long Hits => Get("themetrail.cache.hits");
    public long Misses => Get("themetrail.cache.misses");
    public long Errors => Get("themetrail.cache.errors");

    private long Get(string name)
    {
        lock (_counts) return _counts.GetValueOrDefault(name);
    }

    public void Dispose() => _listener.Dispose();
}

public static class Wait
{
    public static async Task<T> UntilAsync<T>(Func<Task<T?>> probe, TimeSpan? timeout = null) where T : class
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (true)
        {
            var value = await probe();
            if (value is not null) return value;
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Condition was not met in time.");
            await Task.Delay(100);
        }
    }

    public static ActivityListener ListenToTraces()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.SourceName
                || source.Name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }
}
