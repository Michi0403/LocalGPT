using System.Net;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Mcp;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

internal static class SpecialistGatewayFixture
{
    internal static async Task CheckAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var endpoint = services.GetRequiredService<LocalGptMcpEndpoint>();
        var policy = services.GetRequiredService<IOptionsMonitor<McpGatewayOptions>>().CurrentValue;
        var detached = services.GetRequiredService<LocalGptMcpConfigurationPolicy>().NormalizeDraft(policy);
        if (!detached.SpecialistOnly || detached.SpecialistModel != "trained:1" || detached.SpecialistTopic != "Arithmetic" ||
            detached.SpecialistDigest != new string('a',64)) throw new InvalidDataException("Specialist settings lost.");
        async Task<JsonElement> Call(string method, object parameters, int expected = 200, bool auth = true, bool tls = true)
        {
            var context = new DefaultHttpContext { RequestServices = services };
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            context.Connection.LocalPort = LocalGPT.Program.Port;
            context.Request.Host = new HostString("127.0.0.1");
            context.Request.Scheme = tls ? "https" : "http";
            context.Request.Method = "POST";
            if (auth) context.Request.Headers.Authorization = "Bearer " + Environment.GetEnvironmentVariable("LOCALGPT_MCP_API_KEY");
            context.Request.Headers["MCP-Protocol-Version"] = "2025-11-25";
            using var request = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc="2.0", id=1, method, @params=parameters }));
            using var response = new MemoryStream();
            context.Request.Body = request;
            context.Response.Body = response;
            await endpoint.HandlePostAsync(context);
            if (context.Response.StatusCode != expected)
                throw new InvalidDataException($"Unexpected specialist {method} status {context.Response.StatusCode}.");
            return expected == 200 ? JsonSerializer.Deserialize<JsonElement>(response.ToArray()) : default;
        }
        await Call("tools/list", new {}, 401, auth:false);
        await Call("tools/list", new {}, 403, tls:false);
        var hello = (await Call("initialize", new { protocolVersion = "2025-11-25", capabilities = new {} })).GetProperty("result");
        if (hello.GetProperty("capabilities").EnumerateObject().Single().Name != "tools")
            throw new InvalidDataException("Unrelated MCP capabilities were advertised.");
        var list = (await Call("tools/list", new {})).GetProperty("result").GetProperty("tools");
        if (list.GetArrayLength() != 1 || list[0].GetProperty("name").GetString() != "localgpt.specialist.ask")
            throw new InvalidDataException("Gateway did not isolate the specialist tool.");
        foreach (var method in new[] {"resources/list","prompts/list","resources/read","tools/call"})
            if (!(await Call(method, new { name="mcp.client.tools" })).TryGetProperty("error", out _))
                throw new InvalidDataException("Specialist exposed another gateway operation.");
        var drift = await Call("tools/call",new { name="localgpt.specialist.ask",
            arguments=new {question="Synthetic case", revision=new string('b',64)} });
        if (!drift.GetProperty("result").GetProperty("isError").GetBoolean())
            throw new InvalidDataException("Model revision mismatch allowed.");
        // Replace only the isolated fixture's loopback transport. Exercise the actual registry and MCP serializer.
        var runtime = services.GetRequiredService(typeof(LocalGptMcpEndpoint).Assembly.GetType("LocalGPT.Services.McpSpecialistRuntime", true)!);
        var field = runtime.GetType().GetField("http", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var original = (HttpClient)field.GetValue(runtime)!;
        using var offline = new HttpClient(new FakeInference()) { BaseAddress = original.BaseAddress };
        field.SetValue(runtime, offline);
        try
        {
            var reply = (await Call("tools/call", new { name="localgpt.specialist.ask",
                arguments=new { question="Six times nine?", revision=detached.SpecialistDigest } })).GetProperty("result");
            var data = reply.GetProperty("structuredContent");
            if (reply.GetProperty("isError").GetBoolean() || data.GetProperty("value").GetProperty("text").GetString() != "54")
                throw new InvalidDataException("Specialist reply failed at gateway with status " + data.GetProperty("status").GetString());
        }
        finally { field.SetValue(runtime, original); }
        Console.WriteLine("Passed MCP gateway bearer, TLS, discovery, revision, full specialist response and isolation checks.");
    }

    private sealed class FakeInference : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.AbsolutePath switch
                {
                    "/api/tags" => System.Net.Http.Json.JsonContent.Create(new { models=new[] { new { name="trained:1", digest=new string('a',64) } } }),
                    "/api/generate" => System.Net.Http.Json.JsonContent.Create(new { model="trained:1", response="54", done=true, eval_count=1 }),
                    _ => throw new InvalidOperationException()
                }
            });
    }
}
