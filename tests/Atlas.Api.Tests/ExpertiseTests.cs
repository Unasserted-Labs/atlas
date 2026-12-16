using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Atlas.Api.Research;
using Atlas.Api.Specialists;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Atlas.Api.Tests;

public sealed partial class ExpertiseTests
{
    private const string Library = "/api/library";
    private const string Tools = "/agent/v1/library/";

    private static async Task<Execution> Turn(HttpClient owner, TurnRequest request)
    {
        var response = await owner.PostAsJsonAsync(Library + "/turns", request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var run = (await response.Content.ReadFromJsonAsync<Execution>())!;
        for (var i = 0; i < 200 && run.Status is "running" or "queued"; ++i)
        {
            await Task.Delay(25);
            run = (await owner.GetFromJsonAsync<Execution>(Library + "/turns/" + run.Id))!;
        }
        Assert.True(run.Status == "completed", run.Error);
        return run;
    }

    [Fact]
    public async Task Oversized_previous_answer_retains_all_three_prototypes_and_the_complete_transcript()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var padding = string.Concat(Enumerable.Repeat("Long explanation of constraints and tradeoffs. ", 220));
        var answer = $"{padding}\n### Three recommended prototypes\n1. Alternating block solver\n{padding}\n" +
            $"2. Sparse granular grid\n{padding}\n3. Hybrid boundary coupling\n{padding}";
        host.Engine.ChatHandler = (_, _) => Task.FromResult(new ChatOutput(answer));
        string? context = null;
        host.Engine.ResearchHandler = (input, _) =>
        {
            context = input.Context;
            return Task.FromResult(new ResearchOutput("Synthetic", [], [new("Boundary constraints", [], "low")])
                { Subject = "Prototype evaluation" });
        };
        var first = await Turn(owner, new("Which prototypes should we build?", "start"));
        var next = await Turn(owner, new("Ok research those 3 topics.", "next", SessionId: first.SessionId));
        Assert.Equal("learn", next.Plan.Mode);
        Assert.Contains("Alternating block solver", context);
        Assert.Contains("Sparse granular grid", context);
        Assert.Contains("Hybrid boundary coupling", context);
        Assert.Contains("Excerpts", context);
        Assert.True(next.Context!.Excerpted);
        Assert.InRange(next.Context.HistoryTokens, 1, 4000);
        Assert.InRange(context!.Length, 1, 12500);
        Assert.Equal(answer, library.Session(first.SessionId).First().Result!.Answer);
    }

    [Theory]
    [InlineData("I want to understand how to build a fully destructible three-dimensional matter simulation. Investigate the most promising approaches and preserve what we learn for future implementation work.", "learn")]
    [InlineData("My team needs to forecast revenue. Could you please look into seasonal effects?", "learn")]
    [InlineData("Given our constraints, could you investigate payment providers and summarize the differences?", "learn")]
    [InlineData("Okay, let's investigate deployment rollbacks.", "learn")]
    [InlineData("Could you explain the research on seasonal effects?", "ask")]
    [InlineData("What does research say about pricing?", "ask")]
    [InlineData("Do not search. Investigate new options only if needed.", "ask")]
    [InlineData("Rewrite this sentence. Research the options.", "ask")]
    [InlineData("Ok research those 3 topics.", "ask")]
    public async Task Natural_intent_respects_authorization(string prompt, string expected)
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var calls = 0;
        host.Engine.ResearchHandler = (_, _) =>
        {
            ++calls;
            return Task.FromResult(new ResearchOutput("Demo", [], []));
        };
        Assert.Equal(expected, (await Turn(owner, new(prompt, "auto"))).Plan.Mode);
        Assert.Equal("ask", (await Turn(owner, new(prompt, "ask", "ask"))).Plan.Mode);
        Assert.Equal(expected == "learn" ? 1 : 0, calls);
        Assert.Equal("learn", (await Turn(owner, new(prompt, "learn", "learn"))).Plan.Mode);
    }

    [Fact]
    public async Task Follow_up_resolves_whole_turns_then_groups_supported_findings_and_reuses_subjects()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var calls = 0;
        string? context = null;
        host.Engine.ChatHandler = (_, _) => Task.FromResult(new ChatOutput("Compare " + new string('x', 1650) +
            "\nRigid bodies, structural bonds, beam lattices, FEM, cellular automata and MPM."));
        host.Engine.ResearchHandler = (input, _) =>
        {
            calls++;
            context = input.Context;
            EvidenceFinding Claim(string topic, string text) => new(text, [0], "low") { Kind = "procedure", Topic = topic };
            return Task.FromResult(new ResearchOutput("Synthetic report for discussion only",
                [new("Synthetic evidence", "https://example.org", "fixture")], calls switch
                {
                    1 => [Claim("rigid body dynamics", "Rigid body contacts"), Claim("cellular automata", "Cellular automata rules"),
                        Claim("finite element methods", "Element discretization")],
                    2 => [Claim("cellular automata", "Cellular automata halo exchange")],
                    _ => [Claim("cellular automata", "Cellular automata boundary test"),
                        Claim("rigid body dynamics", "Rigid body restitution"), Claim("rigid body dynamics", "Rigid body inertia")]
                }) { Subject = calls == 1 ? "matter simulation" : "cellular automata" });
        };
        var first = await Turn(owner, new("What approaches could simulate fully destructible 3D matter?", "start"));
        var second = await Turn(owner, new("Research each of those approaches.", "refer", SessionId: first.SessionId));
        Assert.Contains("beam lattices", context);
        Assert.Equal("matter simulation", Assert.Single(library.Heads()).Name);
        var general = second.Result!.Published!;
        Assert.Equal(3, general.Revision.ArtifactIds.Length);
        Assert.DoesNotContain("report for discussion", JsonSerializer.Serialize(library.Export()));
        var deep = await Turn(owner, new("Could you look into sparse cellular automata in 3D?", "deep", Parent: general.Id));
        Assert.Equal(general.Id, deep.Result!.Published!.Revision.Parent);
        var repeated = await Turn(owner, new("Please investigate cellular automata.", "again"));
        Assert.Equal(2, repeated.Result!.Changes!.Length);
        Assert.Equal(3, library.Heads().Length);
        Assert.Equal(2, library.Heads().Single(h => h.Name == "cellular automata").Version);
        Assert.Equal("ask", (await Turn(owner, new("Research this", "unresolved"))).Plan.Mode);
        Assert.Equal(3, calls);
    }

    [Theory]
    [InlineData("Could you look into a fair way to price renewals?", "Subscription pricing")]
    [InlineData("Investigate how to make message handlers safe to retry.", "Idempotent consumers")]
    [InlineData("Please research efficient garden watering.", "Drip irrigation")]
    public async Task Research_uses_a_supported_subject_without_assuming_the_previous_subject_is_a_parent(string prompt, string subject)
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var first = await Turn(owner, new("Document the shipping lanes.", "start", "remember", Specialist: "Logistics"));
        var proposed = subject;
        var count = 0;
        host.Engine.ResearchHandler = (_, _) => Task.FromResult(new ResearchOutput("Synthetic summary",
            [new("Fixture", "https://example.org", "Synthetic source")],
            [new($"Synthetic finding {++count}", [0], "low")]) { Subject = proposed });
        var second = await Turn(owner, new(prompt, "research", SessionId: first.SessionId));
        var saved = second.Result!.Published!;
        Assert.Equal(subject, saved.Revision.Name);
        Assert.Null(saved.Revision.Parent);
        proposed = subject.ToUpperInvariant();
        var further = await Turn(owner, new("Investigate those options more deeply.", "follow", SessionId: first.SessionId));
        Assert.Equal(saved.Id, further.Result!.Published!.Revision.Previous);
        proposed = "each of those approaches";
        var invalid = await Turn(owner, new(prompt, "fragment"));
        Assert.Null(invalid.Result!.Published);
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        Assert.Equal(2, library.Heads().Length);
        Assert.Equal(2, library.Heads().Single(x => x.Name == subject).Version);
    }

    [Fact]
    public async Task A_term_older_than_64_revisions_finds_the_active_record_within_scope_and_preserves_historical_pins()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var original = (await Turn(owner, new("Always archive with zebracloud.", "first", "remember",
            Specialist: "Archiving"))).Result!.Published!;
        for (int i = 0; i < 65; i++)
            await Turn(owner, new($"Archive retention test {i}", $"retention-{i}", "remember", Specialist: "Archiving"));
        const string query = "zebracloud";
        var active = library.Context(new(query));
        Assert.Contains(original.Id, active.EvidenceSnapshotIds);
        Assert.True(active.Truncated);
        Assert.False(active.TraversalLimited);
        Assert.Empty(library.Context(new(query), []).SnapshotIds);

        var newer = (await Turn(owner, new("Update the storage decision", "replace", "remember",
            Specialist: "Archiving", Lessons: [new("Keep local copies.", "correction",
                Supersedes: original.Revision.ArtifactIds.Single())]))).Result!.Published!;
        var corrected = library.Context(new(query));
        Assert.Contains(newer.Id, corrected.EvidenceSnapshotIds);
        Assert.DoesNotContain(original.Id, corrected.EvidenceSnapshotIds);
        var pinned = library.Context(new(query, [original.Id]));
        Assert.Contains(original.Id, pinned.EvidenceSnapshotIds);
        Assert.DoesNotContain(newer.Id, pinned.EvidenceSnapshotIds);
    }

    [Fact]
    public async Task Correction_preserves_identity_and_historical_context_and_rejects_the_entire_stale_batch()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var original = (await Turn(owner, new("Synthetic 9 ms", "start", "remember", Specialist: "Grid solver"))).Result!.Published!;
        var a = original.Revision.Records!.Single();
        var request = new TurnRequest("Recheck timing", "correct", "remember", Pins: [original.Id],
            Lessons: [new("Synthetic 12 ms", "correction", Supersedes: a.ArtifactId)]);
        var revised = (await Turn(owner, request)).Result!.Published!;
        var b = revised.Revision.Records!.Single();
        Assert.Equal(a.Item.Record!.Id, b.Item.Record!.Id);
        Assert.Equal(2, b.Item.Record.Version);
        var conflict = (await Turn(owner, new("Different hardware", "other", "remember", Pins: [revised.Id],
            Lessons: [new("Synthetic 15 ms", Contradicts: b.ArtifactId)]))).Result!.Published!;
        var current = library.Context(new("Grid solver"));
        Assert.Contains("12 ms", current.Evidence);
        Assert.Contains("15 ms", current.Evidence);
        Assert.Contains("Conflicts with", current.Evidence);
        Assert.DoesNotContain("9 ms", current.Evidence);
        Assert.DoesNotContain("12 ms", library.Context(new("Grid", [original.Id])).Evidence);
        Assert.Contains("9 ms", library.Context(new("Grid", [original.Id])).Evidence);
        var stale = request with { IdempotencyKey = "stale", Lessons =
            [new("A second topic", Topic: "Other subject"), new("Invalid", Supersedes: a.ArtifactId)] };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Library + "/turns", stale)).StatusCode);
        Assert.Null((await Turn(owner, new("Fixed a typo.", "trivial", "remember"))).Result!.Published);
        Assert.Equal(conflict.Id, Assert.Single(library.Heads()).Current);
        var tiny = library.Context(new("Grid solver", Characters: 512, Tokens: 256));
        Assert.InRange(tiny.EstimatedTokens, 0, 256);
        Assert.NotEmpty(tiny.Omitted!);
        var id = original.Revision.SpecialistId;
        (await owner.PostAsJsonAsync(Library + "/catalog/" + id, new CatalogEntry("Spatial grids", true))).EnsureSuccessStatusCode();
        Assert.Empty(library.Heads());
        Assert.Empty(library.Context(new("Spatial grids")).SnapshotIds);
        Assert.Equal("Grid solver", library.Inspect(original.Id).Snapshot.Revision.Name);
        Assert.Equal("Spatial grids", library.Inspect(original.Id).Specialist.Name);
    }

    [Fact]
    public async Task Restricted_connection_cannot_access_inherited_knowledge_or_redirect_contributions()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var hidden = (await Turn(owner, new("Confidential assessment", "a", "remember", Specialist: "Market strategy"))).Result!.Published!;
        var visible = (await Turn(owner, new("Retention formula", "b", "remember", Specialist: "Pricing", Parent: hidden.Id))).Result!.Published!;
        var grant = await AtlasFactory.Grant(owner, visible.Revision.SpecialistId, true);
        using var agent = AtlasFactory.Agent(grant);
        Task<HttpResponseMessage> Call(string op, object body) => agent.PostAsJsonAsync(Tools + op, body);
        foreach (var id in new[] { hidden.Id, hidden.Revision.SpecialistId, hidden.Revision.ArtifactIds[0] })
            Assert.Equal(HttpStatusCode.NotFound, (await Call("inspect", new { id })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Call("context", new { lookup = new Lookup("Pricing", [hidden.Id]) })).StatusCode);
        var brief = await (await Call("context", new { lookup = new Lookup("Pricing") })).Content.ReadAsStringAsync();
        Assert.Contains("Retention formula", brief);
        Assert.DoesNotContain("Confidential", brief);
        Assert.DoesNotContain(hidden.Id, await (await Call("inspect", new { id = visible.Id })).Content.ReadAsStringAsync());
        Assert.DoesNotContain("Market strategy", await (await Call("inspect", new { })).Content.ReadAsStringAsync());
        var turn = new TurnRequest("Fix price rounding", "code", Provenance: "Fixture",
            Lessons: [new("Round once at the boundary", "procedure")], Code: new("example/store", "abc123", "Mock tests", "billing.cs"));
        var response = await Call("remember", new { turn });
        response.EnsureSuccessStatusCode();
        var saved = (await response.Content.ReadFromJsonAsync<Execution>())!.Result!.Published!;
        Assert.Equal(visible.Id, saved.Revision.Previous);
        Assert.Equal("billing.cs", saved.Revision.Records!.Single().Item.Record!.Code!.Path);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("remember", new {turn = turn with { IdempotencyKey = "denied",
            Lessons = [new("Different evidence", Topic: "Market strategy")] }})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("learn", new {turn})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("ask", new {turn})).StatusCode);
        (await owner.PostAsJsonAsync(Library + "/policy", new LearningPolicy(false))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("remember", new {turn = turn with { IdempotencyKey = "new" }})).StatusCode);
        (await owner.PostAsJsonAsync("/api/connections/" + grant.Grant.Id + "/revoke", new {})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Call("inspect", new {})).StatusCode);
        Assert.DoesNotContain(grant.Token, File.ReadAllText(Path.Combine(host.Root,"connections.json")));
        Assert.Single(host.Services.GetRequiredService<SpecialistLibrary>().Inspect(hidden.Id).History);
    }

    [Fact]
    public async Task Multi_head_receipt_recovers_after_manifest_publish_before_checkpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var request = new TurnRequest("Comparison fixture", "atomic", "remember", Lessons:
            [new("Use fixed timesteps", Topic: "Numerical integration"), new("Profile transfers", Topic: "GPU computing")]);
        string[] ids;
        using (var host = new AtlasFactory(directory))
        using (var owner = host.CreateClient())
        {
            var run = await Turn(owner, request);
            ids = run.Result!.Changes!.Select(s => s.Id).ToArray();
            Assert.Equal(2, ids.Length);
            var file = Path.Combine(directory, "library", "runs", run.Id + ".json");
            var interrupted = JsonNode.Parse(await File.ReadAllTextAsync(file))!;
            interrupted["status"] = "queued";
            interrupted["publication"] = interrupted["changes"] = interrupted["answer"] = interrupted["knowledge"] = null;
            await File.WriteAllTextAsync(file, interrupted.ToJsonString());
        }
        using (var host = new AtlasFactory(directory))
        using (var owner = host.CreateClient())
        {
            var recovered = await Turn(owner, request);
            Assert.Equal(ids, recovered.Result!.Changes!.Select(s => s.Id));
            Assert.Equal(2, recovered.Knowledge!.Added);
            Assert.All(host.Services.GetRequiredService<SpecialistLibrary>().Heads(), h => Assert.Equal(1, h.Version));
        }
    }
}
