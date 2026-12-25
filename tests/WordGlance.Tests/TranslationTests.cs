using System.Net;
using System.Text.Json;
using WordGlance;

internal static class TranslationTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json) };
    private static async Task<bool> Throws<T>(Func<Task> action, string? contains = null) where T : Exception
    {
        try { await action(); return false; }
        catch (T ex) { return contains is null || ex.Message.Contains(contains); }
    }

    public static async Task<bool> Run()
    {
        var settings = new TranslationSettings(true, "https://example.invalid/v1/", "test-model", "test-key", "translate to Chinese");
        const string original = "The FIFO crosses two clock domains.\nKeep AXI unchanged.";
        bool requestCorrect = false;
        int sends = 0;
        using var http = new HttpClient(new FakeHandler(async (request, token) =>
        {
            sends++;
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root = doc.RootElement;
            requestCorrect = request.Method == HttpMethod.Post && request.RequestUri!.AbsoluteUri == "https://example.invalid/v1/chat/completions" &&
                request.Headers.Authorization?.ToString() == "Bearer test-key" && root.GetProperty("model").GetString() == "test-model" &&
                root.GetProperty("messages")[0].GetProperty("role").GetString() == "system" &&
                root.GetProperty("messages")[1].GetProperty("content").GetString() == original && !root.GetProperty("stream").GetBoolean();
            return Response(HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"content\":\"FIFO 跨越两个时钟域。\"}}]}");
        }));
        var client = new TranslationClient(http);
        var results = new List<(string, bool)>();
        results.Add(("translation parses answer", await client.TranslateAsync(settings, original, default) == "FIFO 跨越两个时钟域。"));
        results.Add(("translation sends correct URL, bearer, model, prompt and full text", requestCorrect));
        results.Add(("translation disabled prevents request", await Throws<InvalidOperationException>(() => client.TranslateAsync(settings with { Enabled = false }, original, default)) && sends == 1));
        results.Add(("translation rejects oversized text before sending", await Throws<ArgumentException>(() => client.TranslateAsync(settings, new string('x', 12001), default)) && sends == 1));
        results.Add(("translation rejects insecure remote URL", await Throws<ArgumentException>(() => client.TranslateAsync(settings with { BaseUrl = "http://example.invalid/v1" }, original, default)) && sends == 1));
        results.Add(("translation accepts localhost HTTP and full endpoint", (settings with { BaseUrl = "http://localhost:8080/v1/chat/completions" }).Endpoint().AbsoluteUri == "http://localhost:8080/v1/chat/completions"));
        results.Add(("translation rejects query parameters", await Throws<ArgumentException>(() => client.TranslateAsync(settings with { BaseUrl = "https://example.invalid/v1?key=secret" }, original, default))));
        using var denied = new HttpClient(new FakeHandler((_, _) => Task.FromResult(Response(HttpStatusCode.Unauthorized, "secret"))));
        results.Add(("translation handles HTTP 401", await Throws<InvalidOperationException>(() => new TranslationClient(denied).TranslateAsync(settings, original, default), "401")));
        using var bad = new HttpClient(new FakeHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK, "not json"))));
        results.Add(("translation handles invalid JSON", await Throws<InvalidOperationException>(() => new TranslationClient(bad).TranslateAsync(settings, original, default), "JSON")));
        using var empty = new HttpClient(new FakeHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK, "{\"choices\":[]}"))));
        results.Add(("translation handles empty answer", await Throws<InvalidOperationException>(() => new TranslationClient(empty).TranslateAsync(settings, original, default))));
        using var waiting = new HttpClient(new FakeHandler(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return Response(HttpStatusCode.OK, "{}"); }));
        using var cancellation = new CancellationTokenSource(30);
        results.Add(("translation cancellation", await Throws<OperationCanceledException>(() => new TranslationClient(waiting).TranslateAsync(settings, original, cancellation.Token))));
        foreach (var (name, ok) in results) Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}");
        return results.All(x => x.Item2);
    }
}
