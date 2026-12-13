using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Atlas.Api.Research;
using Atlas.Api.Specialists;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Atlas.Api.Tests;

public sealed class ExpertiseTests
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
    public async Task Follow_up_resolves_whole_turns_then_groups_supported_findings_and_reuses_subjects()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var calls = 0;
        string? context = null;
        host.Engine.ChatHandler = (_, _) => Task.FromResult(new ChatOutput("Compare " + new string('x', 1650) +
            "\nRigid bodies, structural bonds, beam lattices, FEM, cellular automata and MPM.", []));
        host.Engine.ResearchHandler = (input, _) =>
        {
            calls++;
            context = input.Context;
            Assert.True(input.Curate);
            EvidenceFinding Claim(string topic, string text) => new(text, [0], "low") { Kind = "procedure", Topic = topic };
            return Task.FromResult(new ResearchOutput("Synthetic report for discussion only",
                [new("Synthetic evidence", "https://example.org", "fixture")], calls switch
                {
                    1 => [Claim("rigid body dynamics", "Rigid body contacts"), Claim("cellular automata", "Cellular automata rules"),
                        Claim("finite element methods", "Element discretization")],
                    2 => [Claim("cellular automata", "Cellular automata halo exchange")],
                    _ => [Claim("cellular automata", "Cellular automata boundary test"),
                        Claim("rigid body dynamics", "Rigid body restitution"), Claim("rigid body dynamics", "Rigid body inertia")]
                }, []) { Subject = calls == 1 ? "each of those approaches" : input.Title });
        };
        var first = await Turn(owner, new("What approaches could simulate fully destructible 3D matter?", "start"));
        var second = await Turn(owner, new("Research each of those approaches.", "refer", SessionId: first.SessionId));
        Assert.Contains("beam lattices", context);
        Assert.Equal("matter simulation", Assert.Single(library.Heads()).Name);
        var general = second.Result!.Published!;
        Assert.Equal(3, general.Revision.ArtifactIds.Length);
        Assert.DoesNotContain("report for discussion", JsonSerializer.Serialize(library.Export()));
        var deep = await Turn(owner, new("Could you look into sparse cellular automata in 3D?", "deep"));
        Assert.Equal(general.Id, deep.Result!.Published!.Revision.Parent);
        var repeated = await Turn(owner, new("Please investigate cellular automata.", "again"));
        Assert.Equal(2, repeated.Result!.Changes!.Length);
        Assert.Equal(3, library.Heads().Length);
        Assert.Equal(2, library.Heads().Single(h => h.Name == "cellular automata").Version);
        Assert.Equal("ask", (await Turn(owner, new("Research this", "unresolved"))).Plan.Mode);
        Assert.Equal(3, calls);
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
    public async Task Scoped_report_cannot_cross_project_or_spend_and_policy_revocation_is_effective()
    {
        using var host = new IntegrationTestHost();
        using var owner = host.CreateClient();
        var (project, root) = await host.SetupAsync(owner);
        var grant = await host.GrantAsync(owner, root, "readProject", "contributeProject");
        using var connection = IntegrationTestHost.Agent(grant.Url, grant.Token);
        var turn = new TurnRequest("Implement a chunked solver", "benchmark", Provenance: "Synthetic test",
            Lessons: [new("Private halo procedure", "procedure", "Sparse grids")], Code: new("sample", "abc123", "Synthetic only"));
        var body = new { turn, project };
        Task<HttpResponseMessage> Call(string method, object data) => connection.PostAsJsonAsync(Tools + method, data);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("remember", body)).StatusCode);
        var url = Library + "/policy?project=" + project;
        (await owner.PostAsJsonAsync(url, new LearningPolicy(true, true))).EnsureSuccessStatusCode();
        var write = await Call("remember", body);
        write.EnsureSuccessStatusCode();
        var saved = (await write.Content.ReadFromJsonAsync<Execution>())!.Result!.Published!;
        var retry = await Call("remember", body);
        Assert.Equal(saved.Id, (await retry.Content.ReadFromJsonAsync<Execution>())!.Result!.Published!.Id);
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        Assert.Empty(library.Heads());
        Assert.Empty(library.Heads("unrelated"));
        Assert.DoesNotContain("Private", JsonSerializer.Serialize(library.Export()));
        var record = saved.Revision.ArtifactIds.Single();
        Assert.Contains("abc123", library.Context(new("Sparse grids", Project: project)).Evidence);
        Assert.Throws<AtlasProblem>(() => library.Context(new("Grid", [saved.Id], Project: "unrelated")));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/specialists/artifact/" + record)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/specialists/snapshot/" + saved.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("inspect", new { project = "unrelated", id = record })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("learn", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("ask", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("remember", new { turn })).StatusCode);
        (await owner.PostAsJsonAsync(url, new LearningPolicy(false))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await Call("remember", new { project, turn = turn with { IdempotencyKey = "another" } })).StatusCode);
        Assert.Contains("Private halo", await (await Call("inspect", new { id = record, project })).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Multi_head_receipt_recovers_after_manifest_publish_before_checkpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var request = new TurnRequest("Comparison fixture", "atomic", "remember", Lessons:
            [new("Use fixed timesteps", Topic: "Numerical integration"), new("Profile transfers", Topic: "GPU computing")]);
        string[] ids;
        using (var host = new IntegrationTestHost(directory))
        using (var owner = host.CreateClient())
        {
            var run = await Turn(owner, request);
            ids = run.Result!.Changes!.Select(s => s.Id).ToArray();
            Assert.Equal(2, ids.Length);
            var file = Path.Combine(directory, "provider", "specialists-v1", "runs", run.Id + ".json");
            var interrupted = JsonNode.Parse(await File.ReadAllTextAsync(file))!;
            interrupted["status"] = "queued";
            interrupted["publication"] = interrupted["changes"] = interrupted["answer"] = null;
            await File.WriteAllTextAsync(file, interrupted.ToJsonString());
        }
        using (var host = new IntegrationTestHost(directory))
        using (var owner = host.CreateClient())
        {
            Assert.Equal(ids, (await Turn(owner, request)).Result!.Changes!.Select(s => s.Id));
            Assert.All(host.Services.GetRequiredService<SpecialistLibrary>().Heads(), h => Assert.Equal(1, h.Version));
        }
    }
}
