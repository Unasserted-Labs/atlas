using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Hosting;
using Atlas.Api.Integrations;
using Atlas.Api.Research;
using Atlas.Api.Specialists;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Atlas.Api.Tests;

public sealed class SpecialistTests
{
    private const string Url = "/api/library";
    private const string Agent = "/agent/v1/library/";
    private static async Task<Execution> Send(HttpClient client, TurnRequest request, bool wait = true)
    {
        var response = await client.PostAsJsonAsync(Url + "/turns", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var turn = (await response.Content.ReadFromJsonAsync<Execution>())!;
        for (var i = 0; wait && i < 200 && turn.Status is "queued" or "running"; i++)
        {
            await Task.Delay(25);
            turn = (await client.GetFromJsonAsync<Execution>(Url + "/turns/" + turn.Id))!;
        }
        return turn;
    }

    private static Snapshot Published(Execution turn)
    {
        Assert.Equal("completed", turn.Status);
        return Assert.IsType<Snapshot>(turn.Result!.Published);
    }

    [Fact]
    public async Task SorcerySandbox_simulated_handoff_reuses_pinned_expertise_without_transcripts()
    {
        using var host = new AtlasFactory();
        using var client = host.CreateClient();
        var store = host.Services.GetRequiredService<SpecialistLibrary>();
        int calls = 0;
        host.Engine.ResearchHandler = (input, _) =>
        {
            calls++;
            return Task.FromResult(new ResearchOutput($"Simulated {input.Title} evidence {calls}",
                [new("Simulation fixture", "https://example.org/fixture", "Synthetic only")],
                [new($"Simulated advice {calls}: validate chunk halos.", [0], "low")]) { Subject = "Cellular automata" });
        };
        var general = await Send(client, new("Research matter simulation.", "a", Specialist: "Matter simulation"));
        var granular = await Send(client, new("Research granular matter.", "b", SessionId: general.SessionId, Specialist: "Granular matter", Parent: Published(general).Id));
        var cells = await Send(client, new("Research cellular automata.", "c", SessionId: general.SessionId, Specialist: "Cellular automata", Parent: Published(granular).Id));
        var deeper = await Send(client, new("Investigate GPU kernels more deeply.", "d", SessionId: general.SessionId));
        Assert.Equal(Published(general).Id, Published(granular).Revision.Parent);
        Assert.Equal(Published(granular).Id, Published(cells).Revision.Parent);
        Assert.Equal(Published(cells).Id, Published(deeper).Revision.Previous);
        Assert.Equal(3, store.Heads().Length);
        Assert.Equal(4, calls);

        const string task = "Implement a chunked three-dimensional granular solver using cellular automata";
        var ordinary = new { Task = task };
        var specialist = store.Context(new(task, Characters: 2000));
        Assert.DoesNotContain("chunk halos", JsonSerializer.Serialize(ordinary));
        Assert.Contains("chunk halos", specialist.Evidence);
        Assert.Contains(Published(deeper).Id, specialist.SnapshotIds);
        Assert.InRange(specialist.Evidence.Length, 1, 2000);

        var before = JsonSerializer.Serialize(store.Inspect(Published(cells).Id).Snapshot);
        var report = new TurnRequest("Simulated benchmark: 7 ms at 64³", "e", "remember",
            Pins: [Published(deeper).Id], Provenance: "SorcerySandbox mock solver r1", Limitations: "Synthetic only");
        var benchmark = Published(await Send(client, report));
        Assert.Equal(3, benchmark.Revision.Version);
        Assert.Equal(benchmark.Id, Published(await Send(client, report)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Url + "/turns", report with { Text = "different" })).StatusCode);
        await Send(client, new("Parent changed", "f", "remember", Pins: [Published(granular).Id]));
        var old = store.Context(new(task, [Published(cells).Id]));
        Assert.DoesNotContain("Parent changed", old.Evidence);
        Assert.DoesNotContain("7 ms", old.Evidence);
        Assert.Contains(Published(granular).Id, old.EvidenceSnapshotIds);
        Assert.Contains(Assert.Single(Published(granular).Revision.ArtifactIds), old.ArtifactIds);
        Assert.Equal(before, JsonSerializer.Serialize(store.Inspect(Published(cells).Id).Snapshot));
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task Independent_sessions_do_not_promote_questions_and_history_survives_restart()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        string id, session, run;
        using (var host = new AtlasFactory(directory))
        using (var client = host.CreateClient())
        {
            var library = host.Services.GetRequiredService<SpecialistLibrary>();
            var engine = (RecordingEngine)host.Services.GetRequiredService<IResearchEngine>();
            var first = await Send(client, new("Explain cellular automata.", "0"));
            Assert.Empty(library.Heads());
            Assert.Null(first.Result!.Published);
            var snap = Published(await Send(client, new("A known limitation", "1", "remember", Specialist: "Automata")));
            id = snap.Id;
            var turns = await Task.WhenAll(new[] { "Private A", "Private B" }.Select(t => Send(client, new(t, t, Pins: [id]))));
            Assert.NotEqual(turns[0].SessionId, turns[1].SessionId);
            session = turns[0].SessionId;
            var follow = await Send(client, new("What did we learn?", "follow", SessionId: session));
            Assert.NotNull(engine.LastChat);
            Assert.Equal("Private A", engine.LastChat.History.First().Content);
            Assert.DoesNotContain("Private B", JsonSerializer.Serialize(engine.LastChat));
            Assert.Null(follow.Result!.Published);
            Assert.DoesNotContain("Private A", JsonSerializer.Serialize(library.Export()));
            Assert.Equal(id, Assert.Single(library.Heads()).Current);
            run = follow.Id;
        }
        using (var host = new AtlasFactory(directory))
        using (var client = host.CreateClient())
        {
            var library = host.Services.GetRequiredService<SpecialistLibrary>();
            Assert.Equal("A known limitation", library.Inspect(id).Snapshot.Revision.Added.Text);
            Assert.Equal(run, library.Session(session).Last().Id);
            var root = Path.Combine(directory, "library");
            var file = Path.Combine(root, "snapshots", id + ".json");
            var data = await File.ReadAllTextAsync(file);
            await File.WriteAllTextAsync(file, "{}");
            Assert.Throws<InvalidDataException>(() => library.Inspect(id));
            await File.WriteAllTextAsync(file, data);
            var checkpoint = Path.Combine(root, "runs", run + ".json");
            var json = JsonNode.Parse(await File.ReadAllTextAsync(checkpoint))!;
            json["status"] = "running";
            json["answer"] = null;
            await File.WriteAllTextAsync(checkpoint, json.ToJsonString());
        }
        using (var host = new AtlasFactory(directory))
        using (var client = host.CreateClient())
        {
            var retry = await Send(client, new("What did we learn?", "follow", SessionId: session));
            Assert.Equal("interrupted", retry.Status);
            Assert.Null(((RecordingEngine)host.Services.GetRequiredService<IResearchEngine>()).LastChat);
        }
    }

    [Fact]
    public async Task Concurrent_reports_form_one_chain_preserving_conflicts_and_limits()
    {
        using var host = new AtlasFactory();
        using var client = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var reports = await Task.WhenAll(Enumerable.Range(1, 12).Select(i => Send(client,
            new($"Conflicting measurement {i} ms " + new string('x', 1500), $"key{i}", "remember",
                Specialist: "Solver", Provenance: $"fixture {i}", Limitations: "Not live"))));
        var head = Assert.Single(library.Heads());
        Assert.Equal(12, head.Version);
        var chain = library.Inspect(head.Current).History;
        Assert.Equal(12, chain.Length);
        Assert.All(reports, r => Assert.Contains(Published(r).Id, chain));
        Assert.Equal(12, chain.Select(id => library.Inspect(id).Snapshot.Revision.Added.Provenance).Distinct().Count());
        var package = library.Context(new("Solver", Characters: 512));
        Assert.True(package.Truncated);
        Assert.True(package.Evidence.Length <= 512);
        foreach (var request in new TurnRequest[] {
            new("Recursive", "a", "learn", Depth: 1), new("Too long", "b", "learn", Seconds: 301),
            new("secret " + Connections.Prefix + new string('q', 43), "c", "remember"), new("Research.", "d", Pins: [.. Enumerable.Repeat(head.Current, 5)]) })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Url + "/turns", request)).StatusCode);
        Assert.Single(library.Heads());
    }

    [Fact]
    public async Task Identical_paid_requests_share_one_invocation_and_cancel_without_publication()
    {
        using var host = new AtlasFactory();
        using var client = host.CreateClient();
        int calls = 0;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Engine.ResearchHandler = async (_, ct) =>
        {
            Interlocked.Increment(ref calls);
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        };
        var request = new TurnRequest("Research sparse chunks", "stable");
        var runs = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Send(client, request, false)));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var id = Assert.Single(runs.Select(r => r.Id).Distinct());
        (await client.PostAsJsonAsync($"{Url}/turns/{id}/cancel", new { })).EnsureSuccessStatusCode();
        Assert.Equal("cancelled", (await Send(client, request)).Status);
        Assert.Equal(1, calls);
        Assert.Empty(host.Services.GetRequiredService<SpecialistLibrary>().Heads());
    }

    [Fact]
    public async Task Ambiguous_intent_and_historical_questions_are_read_only_even_when_research_is_mentioned()
    {
        using var host = new AtlasFactory();
        using var client = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var original = Published(await Send(client, new("Simulated rejection of sweep-and-prune", "first", "remember", Specialist: "Broad phase")));
        await Send(client, new("More recent unrelated evidence", "second", "remember", Pins: [original.Id]));
        foreach (var text in new[] { "Research suggests fewer allocations.", "Remember the result?", "Explain clustering.", "Research this if warranted." })
            Assert.Equal("ask", (await Send(client, new(text, text))).Plan.Mode);
        Assert.Equal("ask", (await Send(client, new("Investigate sparse chunks", "pin", Pins: [original.Id]))).Plan.Mode);
        Assert.Contains("sweep-and-prune", library.Context(new("sweep-and-prune")).Evidence);
        var other = Published(await Send(client, new("Grid collision fixture", "third", "remember", Specialist: "Grid")));
        var package = library.Context(new("Compare", [other.Id, original.Id]));
        Assert.Contains("Grid collision fixture", package.Evidence);
        Assert.Contains("sweep-and-prune", package.Evidence);
        Assert.DoesNotContain("More recent unrelated evidence", package.Evidence);
        Assert.Equal(2, library.Heads().Length);
    }

    [Fact]
    public async Task Removing_control_during_research_prevents_publication_and_other_grants_cannot_cancel()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var id = Published(await Send(owner, new("Initial observation", "seed", "remember", Specialist: "Foams"))).Revision.SpecialistId;
        var grant = await AtlasFactory.Grant(owner, id, true, true);
        using var agent = AtlasFactory.Agent(grant);
        using var other = AtlasFactory.Agent(await AtlasFactory.Grant(owner, id, true, true));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = (RecordingEngine)host.Services.GetRequiredService<IResearchEngine>();
        engine.ResearchHandler = async (input, ct) =>
        {
            started.TrySetResult();
            await finish.Task.WaitAsync(ct);
            return new("Simulated", [], [new("fixture", [], "low")]);
        };
        var receipt = await agent.PostAsJsonAsync(Agent + "learn", new { turn = new TurnRequest("Foams", "once") });
        receipt.EnsureSuccessStatusCode();
        var turn = (await receipt.Content.ReadFromJsonAsync<Execution>())!;
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(Agent + "cancel", new { turn.Id })).StatusCode);
        (await owner.PostAsJsonAsync("/api/connections/" + grant.Grant.Id + "/revoke", new { })).EnsureSuccessStatusCode();
        finish.TrySetResult();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        for (int i = 0; i < 200 && library.Status(turn.Id).Status == "running"; i++) await Task.Delay(25);
        Assert.Equal("failed", library.Status(turn.Id).Status);
        Assert.Equal(1, Assert.Single(library.Heads()).Version);
    }

    [Fact]
    public async Task Live_contract_rejects_unsupported_outputs_and_sensitive_content_before_persistence()
    {
        using var host = new AtlasFactory();
        using var client = host.CreateClient();
        host.Engine.InfoHandler = () => new("openai", "Fixture", true, "Offline", "test");
        var token = Connections.Prefix + new string('q', 43);
        host.Engine.ResearchHandler = (_, _) => Task.FromResult(new ResearchOutput("Unsourced", [], [new("Guess", [], "low")]));
        Assert.Equal("failed", (await Send(client, new("Research algorithms", "bad"))).Status);
        host.Engine.ResearchHandler = (_, _) => Task.FromResult(new ResearchOutput("Sensitive",
            [new("Source", "https://example.org", token)], [new("Claim", [0], "low")]));
        var failed = await Send(client, new("Research algorithms", "secret"));
        Assert.Equal("failed", failed.Status);
        Assert.DoesNotContain(token, await client.GetStringAsync(Url + "/sessions/" + failed.SessionId));
        Assert.Empty(host.Services.GetRequiredService<SpecialistLibrary>().Heads());
        host.Engine.ResearchHandler = (_, _) => Task.FromResult(new ResearchOutput("Sourced fixture",
            [new("Observed source", "https://example.org", "fixture")], [new("Claim", [0], "high"), new("Guess", [], "low")], new(100, 50, 1)));
        var done = await Send(client, new("Research algorithms", "good", Specialist: "Algorithms"));
        Assert.Equal("Claim", Assert.Single(Published(done).Revision.Added.Findings).Text);
        Assert.Equal(100, done.Result!.Usage!.InputTokens);
    }

    [Fact]
    public async Task Only_six_tools_over_stdio_with_scoped_reads_writes_retries_and_revocation()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var id = Published(await Send(owner, new("Baseline observation", "seed", "remember", Specialist: "Granular solver"))).Revision.SpecialistId;
        using var read = AtlasFactory.Agent(await AtlasFactory.Grant(owner, id));
        foreach (string action in new[] { "learn", "remember", "ask" })
            Assert.Equal(HttpStatusCode.Forbidden, (await read.PostAsJsonAsync(Agent + action, new { turn = new TurnRequest("try", "x") })).StatusCode);
        var grant = await AtlasFactory.Grant(owner, id, true, true);
        var (command, arguments) = LocalAppHost.McpCommand();
        var transport = new StdioClientTransport(new()
        {
            Name = "Specialist tools", Command = command, Arguments = arguments,
            EnvironmentVariables = new Dictionary<string, string?> { ["ATLAS_AGENT_URL"] = grant.Url,
                ["ATLAS_AGENT_TOKEN"] = grant.Token,
                ["DOTNET_ROOT"] = Environment.GetEnvironmentVariable("DOTNET_ROOT") }
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await using var mcp = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
        var names = (await mcp.ListToolsAsync(cancellationToken: timeout.Token)).Select(t => t.Name).Order().ToArray();
        Assert.Equal(["atlas_consult","atlas_context","atlas_execution","atlas_inspect","atlas_learn","atlas_remember"], names);
        async Task<JsonElement> Call(string tool, object input)
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(input));
            var response = await mcp.CallToolAsync(tool, args, cancellationToken: timeout.Token);
            var result = string.Join("", response.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.True(response.IsError != true, result);
            return JsonSerializer.Deserialize<JsonElement>(result);
        }
        var researchCalls = 0;
        host.Engine.ResearchHandler = (_, _) =>
        {
            ++researchCalls;
            return Task.FromResult(new ResearchOutput("No new material.", [], []));
        };
        var data = new { text = "Simulated solver 12 ms", provenance = "mock bench", idempotencyKey = "one" };
        var receipt = await Call("atlas_remember", data);
        Assert.Equal(receipt.GetProperty("id").GetString(), (await Call("atlas_remember", data)).GetProperty("id").GetString());
        var context = await Call("atlas_context", new { task = "implement granular solver" });
        Assert.Contains("12 ms", context.GetProperty("evidence").GetString());
        var artifactId = receipt.GetProperty("result").GetProperty("published").GetProperty("revision").GetProperty("artifactIds")[0];
        Assert.NotEqual(context.GetProperty("snapshotIds")[0].GetString(), artifactId.GetString());
        var record = await Call("atlas_inspect", new { id = artifactId });
        Assert.Equal(data.text, record.GetProperty("artifact").GetProperty("item").GetProperty("text").GetString());
        Assert.Equal(data.provenance, record.GetProperty("artifact").GetProperty("item").GetProperty("provenance").GetString());
        Assert.Contains("mock bench", (await Call("atlas_consult", new { question = "solver" })).GetProperty("answer").GetString());
        Assert.Contains("12 ms", await (await read.PostAsJsonAsync(Agent + "inspect", new { id = context.GetProperty("snapshotIds")[0] })).Content.ReadAsStringAsync());
        Assert.Equal(0, researchCalls);
        Assert.Equal(2, host.Services.GetRequiredService<SpecialistLibrary>().Heads().Single().Version);
        var run = await Call("atlas_learn", new { task = "Granular solver", idempotencyKey = "two" });
        var status = await Call("atlas_execution", new { id = run.GetProperty("id") });
        Assert.Equal(run.GetProperty("id").GetString(), status.GetProperty("id").GetString());
        for (var i = 0; i < 100 && status.GetProperty("status").GetString() is "queued" or "running"; i++)
        {
            await Task.Delay(25);
            status = await Call("atlas_execution", new { id = run.GetProperty("id") });
        }
        Assert.Equal("completed", status.GetProperty("status").GetString());
        Assert.Equal(1, researchCalls);
        Assert.True(status.GetProperty("context").GetProperty("artifactIds").GetArrayLength() >= 1);
        Assert.Equal(0, status.GetProperty("knowledge").GetProperty("added").GetInt32());
        Assert.Equal(2, host.Services.GetRequiredService<SpecialistLibrary>().Heads().Single().Version);
        Assert.DoesNotContain(grant.Token, JsonSerializer.Serialize(host.Services.GetRequiredService<SpecialistLibrary>().Export()));
    }
}
