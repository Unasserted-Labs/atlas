using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

// The synthetic adapter below has no Codex fields. Exercise the real grant, hook, journal and MCP endpoints.
public sealed partial class ProjectContinuityTests
{
    private const string Route = "/agent/v1/project/";

    private static async Task ConfigureHost(HttpClient owner, ProjectSetup setup, object options)
    {
        using var response = await owner.PostAsJsonAsync($"/api/projects/{setup.Project.Id}/options", options);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<HostReply> Report(HttpClient client, HostEvent evt)
    {
        using var response = await client.PostAsJsonAsync(Route + "host", evt);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<HostReply>())!;
    }

    [Fact]
    public async Task Synthetic_client_requires_an_active_open_and_fresh_edit_and_a_writable_binding()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "fixture");
        using var client = Adapter(setup);
        using var other = Adapter(await Bind(owner, "other"));
        HostEvent Event(string kind, string turn = "t", string id = "e") =>
            new("fixture", kind, setup.Project.Root, "s", turn, id, Paths: ["Solver.cs"], Prompt: "not retained");

        var first = await Report(client, Event("start"));
        Assert.True(first.Open);
        Assert.False(first.Writable);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.PostAsJsonAsync(Route + "host", Event("start"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Route + "host", Event("unknown"))).StatusCode);
        await ConfigureHost(owner, setup, new { writable = true, captureText = false, autoContinue = true });
        var handle = (await Report(client, Event("prompt"))).Handle;
        Assert.NotNull(handle);
        Assert.NotEqual(first.Handle, handle);
        Assert.False((await client.PostAsJsonAsync(Route + "open", new { first.Handle })).IsSuccessStatusCode);
        Assert.False((await other.PostAsJsonAsync(Route + "open", new { handle })).IsSuccessStatusCode);
        await Report(client, Event("edit"));
        Assert.False((await Report(client, Event("stop"))).Continue);
        (await client.PostAsJsonAsync(Route + "open", new { handle })).EnsureSuccessStatusCode();

        // Retried acknowledgements never clear later edits.
        var receipt = new { handle, expectedHead = "empty", retryKey = "seen", noChange = true };
        await Report(client, Event("prompt", "two"));
        await Report(client, Event("edit", "two"));
        (await client.PostAsJsonAsync(Route + "checkpoint", receipt)).EnsureSuccessStatusCode();
        await Report(client, Event("edit", "two")); // duplicate event
        Assert.False((await Report(client, Event("stop", "two"))).Continue);
        await Report(client, Event("prompt", "three"));
        await Report(client, Event("edit", "three"));
        (await client.PostAsJsonAsync(Route + "checkpoint", receipt)).EnsureSuccessStatusCode();
        Assert.True((await Report(client, Event("stop", "three"))).Continue);
        Assert.False((await Report(client, Event("stop", "three", "new-id"))).Continue);

        await Report(client, Event("prompt", "four"));
        await Report(client, Event("edit", "four"));
        await Report(client, Event("interrupt", "four"));
        Assert.False((await Report(client, Event("stop", "four"))).Continue);
        await Report(client, Event("prompt", "five"));
        await Report(client, Event("edit", "five"));
        Assert.False((await Report(client, Event("stop", "five") with { IsContinuation = true })).Continue);
        await Report(client, Event("prompt", "six"));
        await Report(client, Event("edit", "six"));
        Assert.False((await Report(client, Event("stop", "six") with { Replay = true })).Continue);
        Assert.Empty(await Timeline(owner, setup));
        Assert.DoesNotContain(Directory.EnumerateFiles(Data, "*.json", SearchOption.AllDirectories),
            file => File.ReadAllText(file).Contains("not retained"));
    }

    [Fact]
    public async Task Desktop_fixtures_resume_after_compaction_and_stop_once_across_restart()
    {
        using var fixtures = typeof(ProjectContinuityTests).Assembly.GetManifestResourceStream("CodexDesktopEvents.json")!;
        var events = (await JsonNode.ParseAsync(fixtures))!.AsArray();
        ProjectSetup setup;
        string handle;
        MemoryStream Fixture(int index) => new(JsonSerializer.SerializeToUtf8Bytes(events[index]));
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            setup = await Bind(owner, "solver");
            foreach (var item in events) item!["cwd"] = setup.Project.Root;
            await ConfigureHost(owner, setup, new { writable = true, autoContinue = true, captureText = true });
            using var client = Adapter(setup);
            using var adapter = new CodexAdapter(setup.AgentUrl, setup.Token);
            var start = await adapter.HandleAsync(Fixture(0), default);
            using var startup = JsonDocument.Parse(start);
            var context = startup.RootElement.GetProperty("hookSpecificOutput")
                .GetProperty("additionalContext").GetString()!;
            handle = Regex.Match(context, "ATLAS handle \"([a-f0-9]{32})\"").Groups[1].Value;
            Assert.NotEmpty(handle);
            Assert.Contains("atlas_open", start);
            (await client.PostAsJsonAsync(Route + "open", new { handle })).EnsureSuccessStatusCode();
            await adapter.HandleAsync(Fixture(1), default);
            await adapter.HandleAsync(Fixture(2), default);
            Assert.Contains(handle, await adapter.HandleAsync(Fixture(3), default));
            var result = await adapter.HandleAsync(Fixture(4), default);
            using var stop = JsonDocument.Parse(result);
            Assert.Equal("block", stop.RootElement.GetProperty("decision").GetString());
            var reason = stop.RootElement.GetProperty("reason").GetString();
            Assert.Contains("atlas_checkpoint", reason);
            Assert.Contains(handle, reason);
            Assert.DoesNotContain("Fixed overlapping", result);
            var turn = Assert.Single(await Timeline(owner, setup));
            Assert.Equal("completed", turn.Status);
            Assert.Equal("Solver.cs", Assert.Single(turn.Paths!));
        }
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            var url = (await owner.GetFromJsonAsync<JsonElement>("/api/projects")).GetProperty("agentUrl").GetString()!;
            using var adapter = new CodexAdapter(url, setup.Token);
            Assert.Equal("{}", await adapter.HandleAsync(Fixture(4), default));
            Assert.Equal("{}", await adapter.HandleAsync(Fixture(5), default));
            Assert.Contains(handle, await adapter.HandleAsync(Fixture(3), default));
        }
    }

    [Fact]
    public async Task Retry_spool_only_replays_metadata_under_the_original_grant()
    {
        var directory = Path.Combine(Data, "pending");
        var token = ProjectRegistry.Prefix + new string('a', 43);
        const string url = "http://127.0.0.1:5189";
        MemoryStream Prompt() => new(JsonSerializer.SerializeToUtf8Bytes(new
        {
            hook_event_name = "UserPromptSubmit", cwd = "/private", session_id = "evidence", turn_id = "turnId",
            prompt = "password=neverwrite"
        }));
        using (var offline = new CodexAdapter(url, token, new StubHost(false), directory))
            Assert.Equal("{}", await offline.HandleAsync(Prompt(), default));
        var file = Assert.Single(Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories));
        var text = File.ReadAllText(file);
        foreach (var secret in new[] { "private", "neverwrite", "evidence", token }) Assert.DoesNotContain(secret, text);
        var handler = new StubHost(true);
        using (var other = new CodexAdapter(url, ProjectRegistry.Prefix + new string('b', 43), handler, directory))
            await other.HandleAsync(Prompt(), default);
        Assert.Single(handler.Seen);
        Assert.True(File.Exists(file));
        using var online = new CodexAdapter(url, token, handler, directory);
        await online.HandleAsync(Prompt(), default);
        Assert.Equal(3, handler.Seen.Count);
        Assert.True(handler.Seen.Last().Replay);
        Assert.Null(handler.Seen.Last().Prompt);
        Assert.False(File.Exists(file));
    }

    private sealed class StubHost(bool online) : HttpMessageHandler
    {
        public List<HostEvent> Seen { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!online) throw new HttpRequestException("Service stopped");
            Seen.Add((await request.Content!.ReadFromJsonAsync<HostEvent>(cancellationToken))!);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new HostReply()) };
        }
    }
}
