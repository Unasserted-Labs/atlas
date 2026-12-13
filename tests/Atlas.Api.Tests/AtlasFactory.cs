using System.Net.Http.Json;
using Atlas.Api.Integrations;
using Atlas.Api.Research;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Atlas.Api.Tests;

public sealed class AtlasFactory(string? directory = null) : WebApplicationFactory<Program>
{
    public string Root { get; } = directory ?? Path.Combine(Path.GetTempPath(), "atlas-" + Guid.NewGuid());
    public RecordingEngine Engine { get; } = new();
    public sealed record Setup(Connection Grant, string Token, string Url);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Research:DataPath", Root);
        builder.UseSetting("Integrations:AgentPort", "0");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IResearchEngine>();
            services.AddSingleton<IResearchEngine>(Engine);
        });
    }

    public static async Task<Setup> Grant(HttpClient owner, string id, bool write = false, bool paid = false)
    {
        var response = await owner.PostAsJsonAsync("/api/connections",
            new ConnectionRequest("Fixture", [id], false, write ? id : null, paid));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Setup>())!;
    }
    public static HttpClient Agent(Setup setup)
    {
        var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
            { BaseAddress = new Uri(setup.Url) };
        client.DefaultRequestHeaders.Authorization = new("Bearer", setup.Token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (directory is null && Directory.Exists(Root)) Directory.Delete(Root, true);
    }
}

public sealed class RecordingEngine : IResearchEngine
{
    public Func<EngineInfo>? InfoHandler { get; set; }
    public EngineInfo Info => InfoHandler?.Invoke() ?? new("demo", "Fixture", true, "Controlled", "test");
    public Func<ChatInput, CancellationToken, Task<ChatOutput>>? ChatHandler { get; set; }
    public ChatInput? LastChat { get; private set; }
    public Func<ResearchInput, CancellationToken, Task<ResearchOutput>>? ResearchHandler { get; set; }
    public Task<ResearchOutput> ResearchAsync(ResearchInput input, CancellationToken ct) => ResearchHandler?.Invoke(input, ct)
        ?? Task.FromResult(new ResearchOutput("Demo completed", [], [new("Demo fixture finding", [], "low")]));
    public Task<ChatOutput> ChatAsync(ChatInput input, CancellationToken ct)
    {
        LastChat = input;
        return ChatHandler?.Invoke(input, ct) ?? Task.FromResult(new ChatOutput("Scoped response."));
    }
}
