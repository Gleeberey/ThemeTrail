using System.Net.Http.Json;
using System.Text.Json;

namespace ThemeTrail.Api.IntegrationTests;

public abstract class ApiTestBase(TestEnvironment env)
{
    protected TestEnvironment Env { get; } = env;
    protected HttpClient Client { get; } = env.Testing.CreateClient();

    protected static async Task<JsonElement> Json(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    protected static int[] Ids(JsonElement array)
        => array.EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();

    protected static StringContent JsonBody(string json)
        => new(json, System.Text.Encoding.UTF8, "application/json");

    protected static async Task<JsonElement> AssertProblem(HttpResponseMessage r, int status, bool hasErrors = false)
    {
        Assert.Equal(status, (int)r.StatusCode);
        Assert.StartsWith("application/problem+json", r.Content.Headers.ContentType?.ToString());
        var body = await Json(r);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("message").GetString()));
        if (hasErrors) Assert.True(body.TryGetProperty("errors", out _));
        return body;
    }
}
