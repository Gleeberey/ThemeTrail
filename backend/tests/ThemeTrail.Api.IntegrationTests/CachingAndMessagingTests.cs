using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using StackExchange.Redis;
using Testcontainers.Redis;
using ThemeTrail.Contracts.Messaging;

namespace ThemeTrail.Api.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class CachingAndMessagingTests(TestEnvironment env, InfraFixture infra) : IClassFixture<InfraFixture>
{
    private const string AdminKey = "integration-test-admin-key";

    private Dictionary<string, string?> Settings(bool redis = true, bool rabbit = true, string? ttl = null, string? redisConnection = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Admin:ApiKey"] = AdminKey,
            ["Admin:RateLimit:PermitLimit"] = "100",
            ["RabbitMq:RetryDelay"] = "00:00:00.050",
            ["Cache:ConnectTimeoutMs"] = "300"
        };
        if (redis) settings["Redis:ConnectionString"] = redisConnection ?? infra.RedisConnectionString;
        if (ttl is not null) settings["Cache:DefaultTtl"] = ttl;
        if (rabbit)
        {
            settings["RabbitMq:Host"] = infra.RabbitHost;
            settings["RabbitMq:Port"] = infra.RabbitPort.ToString();
            settings["RabbitMq:UserName"] = "tt";
            settings["RabbitMq:Password"] = "tt";
        }

        return settings;
    }

    private FeatureApiFactory Factory(Dictionary<string, string?> settings) => new(env.AppConnectionString, settings);

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    private static HttpRequestMessage Refresh(int cityId, string? key = AdminKey, string? correlationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/admin/catalog/{cityId}/refresh");
        if (key is not null) request.Headers.Add("X-Admin-Key", key);
        if (correlationId is not null) request.Headers.Add("X-Correlation-ID", correlationId);
        return request;
    }

    // ---- cache -----------------------------------------------------------------------------------------

    [Fact]
    public async Task ReadEndpoints_MissThenHit_WithIdenticalResponses()
    {
        await infra.FlushRedisAsync();
        await using var factory = Factory(Settings(rabbit: false));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        foreach (var url in new[] { "/api/cities", "/api/themes", "/api/routes?cityId=1", "/api/places?cityId=1", "/api/routes/1" })
        {
            var missesBefore = metrics.Misses;
            var hitsBefore = metrics.Hits;

            var first = await client.GetAsync(url);
            var second = await client.GetAsync(url);

            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
            Assert.Equal(1, metrics.Misses - missesBefore);
            Assert.Equal(1, metrics.Hits - hitsBefore);
            Assert.Equal(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        }

        Assert.Equal(0, metrics.Errors);
    }

    [Fact]
    public async Task CachedRouteDetail_KeepsThePath_AndErrorsAreNotCached()
    {
        await infra.FlushRedisAsync();
        await using var factory = Factory(Settings(rabbit: false));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        await client.GetAsync("/api/routes/1");
        var cached = await ReadJson(await client.GetAsync("/api/routes/1"));
        var missing1 = await client.GetAsync("/api/routes/999999");
        var missing2 = await client.GetAsync("/api/routes/999999");

        Assert.True(metrics.Hits >= 1);
        Assert.True(cached.TryGetProperty("path", out _));
        Assert.Equal(HttpStatusCode.NotFound, missing1.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing2.StatusCode);
        Assert.StartsWith("application/problem+json", missing2.Content.Headers.ContentType?.ToString());
        // route 1: miss+hit; unknown route: two misses (null is never cached).
        Assert.Equal(3, metrics.Misses);
    }

    [Fact]
    public async Task Recommendations_AreNotCached()
    {
        await infra.FlushRedisAsync();
        await using var factory = Factory(Settings(rabbit: false));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        var body = new StringContent("{\"cityId\":1,\"themeIds\":[1],\"maxDurationMinutes\":240}", Encoding.UTF8, "application/json");
        await client.PostAsync("/api/recommendations", body);

        Assert.Equal(0, metrics.Hits);
        Assert.Equal(0, metrics.Misses);
    }

    [Fact]
    public async Task Entries_ExpireAfterTheConfiguredTtl()
    {
        await infra.FlushRedisAsync();
        await using var factory = Factory(Settings(rabbit: false, ttl: "00:00:01"));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        await client.GetAsync("/api/cities");
        await client.GetAsync("/api/cities");
        Assert.Equal(1, metrics.Hits);

        await Task.Delay(TimeSpan.FromSeconds(1.8));
        await client.GetAsync("/api/cities");

        Assert.Equal(2, metrics.Misses);
        Assert.Equal(1, metrics.Hits);
    }

    [Fact]
    public async Task WithoutRedis_BehaviourIsUnchanged_AndNoCacheMetricsAreRecorded()
    {
        await using var factory = Factory(Settings(redis: false, rabbit: false));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        var response = await client.GetAsync("/api/cities");
        var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal(0, metrics.Hits + metrics.Misses);
        Assert.DoesNotContain("redis", await ready.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RedisStoppedMidTest_RequestsStillSucceed_AndReadinessIsDegradedNotFailed()
    {
        await using var redis = new RedisBuilder("redis:7-alpine").Build();
        await redis.StartAsync();
        await using var factory = Factory(Settings(rabbit: false, redisConnection: redis.GetConnectionString()));
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();

        await client.GetAsync("/api/cities");
        var healthy = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, healthy.StatusCode);
        Assert.Contains("Healthy", await healthy.Content.ReadAsStringAsync());

        await redis.StopAsync();

        // The client notices the lost connection after a moment; requests must be 200 meanwhile and after.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/cities")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes?cityId=1")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/routes/1")).StatusCode);
        }

        var ready = await Wait.UntilAsync(async () =>
        {
            var response = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            return text.Contains("Degraded") ? text : null;
        }, TimeSpan.FromSeconds(20));

        Assert.Contains("Degraded", ready);
        Assert.True(metrics.Errors > 0);
    }

    // ---- admin endpoint ----------------------------------------------------------------------------------

    [Fact]
    public async Task Admin_WithoutConfiguredKey_IsHidden()
    {
        var settings = Settings(rabbit: false);
        settings["Admin:ApiKey"] = null;
        await using var factory = Factory(settings);
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Refresh(1, key: "anything"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Admin_RejectsMissingAndWrongKey_AcceptsRightKey_AndPublishesTheCommand()
    {
        using var traces = Wait.ListenToTraces();
        await using var factory = Factory(Settings());
        using var client = factory.CreateClient();
        await using var connection = await infra.ConnectRabbitAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(MessagingTopology.CommandsExchange, ExchangeType.Direct, durable: true);
        var queue = (await channel.QueueDeclareAsync(string.Empty, durable: false, exclusive: true, autoDelete: true)).QueueName;
        await channel.QueueBindAsync(queue, MessagingTopology.CommandsExchange, MessagingTopology.CatalogRefreshRequestedRoutingKey);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Refresh(1, key: null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Refresh(1, key: "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(Refresh(999999))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(Refresh(0))).StatusCode);
        Assert.Null(await channel.BasicGetAsync(queue, autoAck: true));

        var accepted = await client.SendAsync(Refresh(3, correlationId: "it-corr-1"));

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var json = await ReadJson(accepted);
        var messageId = json.GetProperty("messageId").GetGuid();
        Assert.Equal(3, json.GetProperty("cityId").GetInt32());

        var delivery = await Wait.UntilAsync(() => channel.BasicGetAsync(queue, autoAck: true));
        Assert.Equal(DeliveryModes.Persistent, delivery.BasicProperties.DeliveryMode);
        Assert.Equal(MessagingTopology.JsonContentType, delivery.BasicProperties.ContentType);
        Assert.Equal(messageId.ToString(), delivery.BasicProperties.MessageId);
        var headers = delivery.BasicProperties.Headers!;
        Assert.Equal("it-corr-1", Encoding.UTF8.GetString((byte[])headers[MessagingTopology.CorrelationIdHeader]!));
        Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", Encoding.UTF8.GetString((byte[])headers[MessagingTopology.TraceParentHeader]!));
        var command = JsonSerializer.Deserialize<CatalogRefreshRequested>(delivery.Body.Span, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(messageId, command!.MessageId);
        Assert.Equal(3, command.CityId);
    }

    [Fact]
    public async Task Admin_WithoutBoundQueue_Returns503_AndWithoutBrokerConfiguration_Returns503()
    {
        await using var noBroker = Factory(Settings(rabbit: false));
        using var noBrokerClient = noBroker.CreateClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await noBrokerClient.SendAsync(Refresh(1))).StatusCode);

        // The exchange exists after the first attempt but nothing consumes the command: not silently lost.
        await using var unrouted = Factory(Settings());
        using var unroutedClient = unrouted.CreateClient();
        await using var connection = await infra.ConnectRabbitAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(MessagingTopology.CommandsExchange, ExchangeType.Direct, durable: true);
        var response = await unroutedClient.SendAsync(Refresh(1));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task Admin_IsRateLimited()
    {
        var settings = Settings(rabbit: false);
        settings["Admin:RateLimit:PermitLimit"] = "2";
        settings["Admin:RateLimit:WindowSeconds"] = "60";
        await using var factory = Factory(settings);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(Refresh(1))).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(Refresh(1))).StatusCode);
        var limited = await client.SendAsync(Refresh(1, key: "wrong"));

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    // ---- CatalogUpdated consumer -------------------------------------------------------------------------

    private static async Task PublishAsync(IChannel channel, byte[] body, Dictionary<string, object?>? headers = null)
    {
        await channel.ExchangeDeclareAsync(MessagingTopology.EventsExchange, ExchangeType.Topic, durable: true);
        await channel.BasicPublishAsync(
            MessagingTopology.EventsExchange,
            MessagingTopology.CatalogUpdatedRoutingKey,
            mandatory: false,
            new BasicProperties { DeliveryMode = DeliveryModes.Persistent, ContentType = "application/json", Headers = headers },
            body);
    }

    private static byte[] Event(int cityId)
        => JsonSerializer.SerializeToUtf8Bytes(
            new CatalogUpdated(Guid.NewGuid(), Guid.NewGuid(), cityId, 1, 1, DateTimeOffset.UtcNow),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public async Task CatalogUpdated_InvalidatesThatCityOnly_AndMalformedMessagesAreDeadLettered()
    {
        await infra.FlushRedisAsync();
        await infra.ResetApiQueuesAsync();
        await using var factory = Factory(Settings());
        using var client = factory.CreateClient();
        using var metrics = new CacheMetricsRecorder();
        await using var redis = await ConnectionMultiplexer.ConnectAsync(infra.RedisConnectionString);

        await using var connection = await infra.ConnectRabbitAsync();
        await using var publishChannel = await connection.CreateChannelAsync();
        await infra.WaitForConsumerAsync();

        // Warm two cities.
        await client.GetAsync("/api/routes?cityId=1");
        await client.GetAsync("/api/routes?cityId=2");
        var hitsBefore = metrics.Hits;
        await client.GetAsync("/api/routes?cityId=1");
        await client.GetAsync("/api/routes?cityId=2");
        Assert.Equal(2, metrics.Hits - hitsBefore);

        await PublishAsync(publishChannel, Event(1));
        await Wait.UntilAsync(async () => (await redis.GetDatabase().StringGetAsync("tt:v1:gen:city:1")).HasValue ? "bumped" : null);

        var missesBefore = metrics.Misses;
        hitsBefore = metrics.Hits;
        await client.GetAsync("/api/routes?cityId=1");
        await client.GetAsync("/api/routes?cityId=2");

        Assert.Equal(1, metrics.Misses - missesBefore);
        Assert.Equal(1, metrics.Hits - hitsBefore);

        // Idempotent: the same event again only bumps the generation again.
        var duplicate = Event(1);
        await PublishAsync(publishChannel, duplicate);
        await PublishAsync(publishChannel, duplicate);
        await Wait.UntilAsync(async () => (long)await redis.GetDatabase().StringGetAsync("tt:v1:gen:city:1") >= 3 ? "ok" : null);

        // Malformed message: dead-lettered, consumer keeps working.
        await PublishAsync(publishChannel, Encoding.UTF8.GetBytes("{ not json"));
        var dead = await Wait.UntilAsync(() => publishChannel.BasicGetAsync(MessagingTopology.CatalogUpdatedApiDeadLetterQueue, autoAck: true));
        Assert.Equal("{ not json", Encoding.UTF8.GetString(dead.Body.Span));
        await PublishAsync(publishChannel, Event(2));
        await Wait.UntilAsync(async () => (await redis.GetDatabase().StringGetAsync("tt:v1:gen:city:2")).HasValue ? "bumped" : null);
    }

    [Fact]
    public async Task CatalogUpdated_WhenRedisIsDown_IsRetriedThenDeadLetteredWithAttemptCount()
    {
        await infra.ResetApiQueuesAsync();
        await using var redis = new RedisBuilder("redis:7-alpine").Build();
        await redis.StartAsync();
        await using var factory = Factory(Settings(redisConnection: redis.GetConnectionString()));
        using var client = factory.CreateClient();
        await client.GetAsync("/api/cities"); // starts the host and connects to Redis

        await using var connection = await infra.ConnectRabbitAsync();
        await using var channel = await connection.CreateChannelAsync();
        await Wait.UntilAsync(async () =>
        {
            await using var probe = await connection.CreateChannelAsync();
            try
            {
                var queue = await probe.QueueDeclarePassiveAsync(MessagingTopology.CatalogUpdatedApiQueue);
                return queue.ConsumerCount > 0 ? queue : null;
            }
            catch (RabbitMQ.Client.Exceptions.OperationInterruptedException)
            {
                return null;
            }
        });

        await redis.StopAsync();
        await PublishAsync(channel, Event(1));

        var dead = await Wait.UntilAsync(() => channel.BasicGetAsync(MessagingTopology.CatalogUpdatedApiDeadLetterQueue, autoAck: true), TimeSpan.FromSeconds(60));

        Assert.Equal(
            MessagingTopology.MaxAttempts.ToString(),
            Encoding.UTF8.GetString((byte[])dead.BasicProperties.Headers![MessagingTopology.AttemptHeader]!));
    }

    [Fact]
    public async Task ReadinessStaysOk_WhenRabbitMqIsNotReachable()
    {
        var settings = Settings(redis: false, rabbit: false);
        settings["RabbitMq:Host"] = "127.0.0.1";
        settings["RabbitMq:Port"] = "1";
        settings["RabbitMq:ReconnectDelay"] = "00:00:00.200";
        await using var factory = Factory(settings);
        using var client = factory.CreateClient();

        var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Contains("Degraded", await ready.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/cities")).StatusCode);
    }
}
