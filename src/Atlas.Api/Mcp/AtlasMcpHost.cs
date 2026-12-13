using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Atlas.Api.Integrations;
using Atlas.Api.Hosting;
using ModelContextProtocol;

namespace Atlas.Api.Mcp;

public static class AtlasMcpHost
{
    public static async Task<int> RunAsync()
    {
        try
        {
            var client = AgentToolClient.FromEnvironment();
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], DisableDefaults = true });
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Services.AddSingleton(client);
            var server = builder.Services.AddMcpServer(options =>
            {
                options.ServerInfo = new() { Name = "atlas", Version = AtlasBuild.Version };
                options.ServerInstructions = SpecialistTools.Instructions;
            }).WithStdioServerTransport();
            server.WithTools<SpecialistTools>();
            using var host = builder.Build(); await host.RunAsync(); return 0;
        }
        catch (Exception error)
        {
            // stdout belongs exclusively to MCP. Never print configuration, credentials, or HTTP details.
            await Console.Error.WriteLineAsync(error is ArgumentException ? error.Message : "ATLAS MCP could not start. Check the local executable, agent URL, and active grant configuration.");
            return 1;
        }
    }
}

/// <summary>The adapter is intentionally unable to call owner routes, even if its base URL is changed.</summary>
public sealed class AgentToolClient : IDisposable
{
    private readonly HttpClient client;
    public AgentToolClient(string url, string token, HttpMessageHandler? handler = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme != "http" ||
            !IPAddress.TryParse(address.Host.Trim('[', ']'), out var ip) || !IPAddress.IsLoopback(ip) ||
            address.AbsolutePath != "/" || address.Query.Length != 0 || address.Fragment.Length != 0 || address.UserInfo.Length != 0)
            throw new ArgumentException("ATLAS_AGENT_URL must be an HTTP loopback IP address with a port and no path, query, or credentials.");
        if (string.IsNullOrWhiteSpace(token) || !token.StartsWith(Connections.Prefix, StringComparison.Ordinal) || token.Length != 55)
            throw new ArgumentException("ATLAS_AGENT_TOKEN must contain the grant copied once from Atlas Settings.");
        client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
            { BaseAddress = address, Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
    public static AgentToolClient FromEnvironment() => new(Environment.GetEnvironmentVariable("ATLAS_AGENT_URL") ?? "",
        Environment.GetEnvironmentVariable("ATLAS_AGENT_TOKEN") ?? "");

    internal Task<string> SpecialistAsync(string operation, Specialists.LibraryEndpoints.ToolRequest request, CancellationToken ct) =>
        PostAsync("library/" + operation, request, ct);

    private async Task<string> PostAsync(string path, object body, CancellationToken ct) => await SendAsync(new(HttpMethod.Post, "agent/v1/" + path)
        { Content = JsonContent.Create(body, options: Specialists.LibraryText.Json) }, ct);
    private async Task<string> SendAsync(HttpRequestMessage request, CancellationToken ct, TimeSpan? requestTimeout = null)
    {
        using (request)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(requestTimeout ?? TimeSpan.FromSeconds(30));
            try
            {
                using var response = await client.SendAsync(request, timeout.Token);
                var body = await response.Content.ReadAsStringAsync(timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    string? detail = null;
                    try { using var json = JsonDocument.Parse(body); if (json.RootElement.TryGetProperty("detail", out var value)) detail = value.GetString(); }
                    catch (JsonException) { }
                    throw new McpException(detail is { Length: <= 2000 } ? detail : "Atlas denied or could not complete this agent request. Review its grant and local status.");
                }
                return body;
            }
            catch (HttpRequestException) { throw new McpException("The local Atlas agent listener is unavailable. Start Atlas and review Agent connections settings."); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new McpException("The local request timed out. Query its durable request/action status or repeat the exact same idempotency key; do not create a new key to repeat an uncertain action."); }
        }
    }
    public void Dispose() => client.Dispose();
}
