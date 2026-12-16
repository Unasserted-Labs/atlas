using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Api.Specialists;
using Microsoft.Extensions.DependencyInjection;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    private static string Groups(ProjectSetup setup) => $"/api/projects/{setup.Project.Id}/specialists";
    private static string Relation(ProjectSetup setup, string source) => $"/api/projects/{setup.Project.Id}/turns/{source}/relation";
    private static async Task<ProjectTreeView> Tree(HttpClient owner, ProjectSetup setup) =>
        (await owner.GetFromJsonAsync<ProjectTreeView>(Groups(setup)))!;

    private static async Task Capture(HttpClient adapter, ProjectSetup setup, string session, string prompt,
        string turn = "1", string[]? paths = null, string answer = "Acknowledged.")
    {
        var root = setup.Project.Root;
        await Send(adapter, new("UserPromptSubmit", root, session, turn, prompt));
        if (paths != null) await Send(adapter, new("PostToolUse", root, session, turn, Paths: paths));
        await Send(adapter, new("Stop", root, session, turn, Answer: answer));
    }

    private static async Task<RecallPackage> Fetch(HttpClient adapter, HookReply reply)
    {
        Assert.NotNull(reply.Receipt);
        var result = await adapter.PostAsJsonAsync(Recall, new { reply.Receipt });
        result.EnsureSuccessStatusCode();
        return (await result.Content.ReadFromJsonAsync<RecallPackage>())!;
    }

    [Fact]
    public async Task Specialist_connects_a_later_domain_term_to_the_original_decision_across_sessions()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "physics");
        using var client = Adapter(setup);
        var root = setup.Project.Root;
        const string decision = "Keep Box3D for solid matter. We rejected writing a custom solver.";
        await Capture(client, setup, "original", decision);
        await Capture(client, setup, "original", "Benchmark solid matter.", "2");
        Assert.Empty((await Tree(owner, setup)).Specialists);
        await Capture(client, setup, "work", "Profile rigid body contacts in solid matter.");
        var group = Assert.Single((await Tree(owner, setup)).Specialists);
        Assert.Equal("Solid matter", group.Name);
        Assert.False(group.Named);
        Assert.Equal(2, group.SessionCount);
        Assert.Equal(3, group.TurnIds.Length);
        await Capture(client, setup, "distractor", "Improve database performance.");
        var reply = await Send(client, new("UserPromptSubmit", root, "later", "1", "Optimize rigid body performance."));
        var result = await Fetch(client, reply);
        Assert.Contains(result.Evidence, e => e.Prompt == decision);
        Assert.DoesNotContain(result.Evidence, e => e.Prompt.Contains("database"));
        var receipt = (await Timeline(owner, setup)).Single(t => t.SessionId == "later").Recall!;
        Assert.Contains("related decision", receipt.Reason);
        Assert.InRange(receipt.Tokens, 1, 800);
        Assert.Null((await Send(client, new("UserPromptSubmit", root, "other", "1", "Explore motion blur shading."))).Receipt);
        Assert.Null(host.Engine.LastChat);
        Assert.DoesNotContain(decision, JsonSerializer.Serialize(host.Services.GetRequiredService<SpecialistLibrary>().Export()));
    }

    [Fact]
    public async Task Repeated_domain_without_a_common_phrase_needs_three_sessions()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "web");
        using var client = Adapter(setup);
        await Capture(client, setup, "a", "Frontend color palette");
        await Capture(client, setup, "b", "Frontend loading indicator");
        Assert.Empty((await Tree(owner, setup)).Specialists);
        await Capture(client, setup, "c", "Frontend keyboard shortcuts");
        var specialist = Assert.Single((await Tree(owner, setup)).Specialists);
        Assert.Equal("Frontend", specialist.Name);
        Assert.Equal(3, specialist.SessionCount);
    }

    [Fact]
    public async Task Distinct_vocabulary_semantic_match_uses_local_resources_or_abstains_in_plain_source_build()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "images");
        using var client = Adapter(setup);
        await Capture(client, setup, "a", "Keep photo resizing.");
        await Capture(client, setup, "b", "Collect monthly revenue.");
        var reply = await Send(client, new("UserPromptSubmit", setup.Project.Root, "c", "1", "Improve image resize."));
        var state = (await Tree(owner, setup)).Semantic;
        if (!typeof(ProjectRegistry).Assembly.GetManifestResourceNames().Contains("AtlasEmbedding/model.safetensors"))
        {
            Assert.Contains("unavailable", state);
            Assert.Null(reply.Receipt);
            return;
        }
        Assert.Contains("potion-base", state);
        Assert.Equal("Keep photo resizing.", Assert.Single((await Fetch(client, reply)).Evidence).Prompt);
        Assert.Contains("local similarity", (await Timeline(owner, setup)).First().Recall!.Reason);
        Assert.Null((await Send(client, new("UserPromptSubmit", setup.Project.Root, "d", "1", "Apply server patches."))).Receipt);
    }

    [Fact]
    public async Task Attributed_edits_and_owner_aliases_are_project_private_durable_links()
    {
        ProjectSetup setup;
        ProjectSpecialist group;
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            setup = await Bind(owner, "editor");
            var other = await Bind(owner, "other");
            using var client = Adapter(setup);
            Directory.CreateDirectory(Path.Combine(setup.Project.Root, "src", "ui"));
            await Capture(client, setup, "a", "Keep the amber tabs.", paths: ["src/ui/Style.cs", ".env", "src/ui/Style.cs"]);
            await Capture(client, setup, "b", "Separate sections.", paths: ["src/ui/Sidebar.cs"]);
            var turns = await Timeline(owner, setup);
            Assert.Equal("src/ui/Style.cs", Assert.Single(turns.Single(t => t.SessionId == "a").Paths!));
            group = Assert.Single((await Tree(owner, setup)).Specialists);
            Assert.Equal("path", group.Kind);
            Assert.Equal("src/ui", group.Name);
            var file = await Send(client, new("UserPromptSubmit", setup.Project.Root, "c", "1", "Review src/ui/Style.cs"));
            Assert.Contains((await Fetch(client, file)).Evidence, e => e.Prompt == "Keep the amber tabs.");
            var edit = new EditSpecialist(group.Id, "Editor", ["Wayfinding"], false, group.TurnIds, group.Version);
            (await owner.PostAsJsonAsync(Groups(setup), edit)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Groups(other), edit with { Id = null })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Groups(setup), edit)).StatusCode);
            Assert.Empty((await Tree(owner, other)).Specialists);
        }
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            var config = await owner.GetFromJsonAsync<JsonElement>("/api/projects");
            using var client = Adapter(setup with { AgentUrl = config.GetProperty("agentUrl").GetString()! });
            await Capture(client, setup, "more", "Identify focus states.", paths: ["src/ui/Focus.cs"]);
            var updated = Assert.Single((await Tree(owner, setup)).Specialists);
            Assert.True(updated.Named);
            Assert.Equal(group.Id, updated.Id);
            Assert.Equal(3, updated.SessionCount);
            var match = await Send(client, new("UserPromptSubmit", setup.Project.Root, "d", "1", "Wayfinding"));
            Assert.Contains((await Fetch(client, match)).Evidence, e => e.Prompt == "Keep the amber tabs.");
            var hide = new EditSpecialist(updated.Id, updated.Name, updated.Aliases, true, updated.TurnIds, updated.Version);
            var stale = hide with { Version = group.Version, TurnIds = group.TurnIds };
            Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Groups(setup), stale)).StatusCode);
            (await owner.PostAsJsonAsync(Groups(setup), hide)).EnsureSuccessStatusCode();
            Assert.Null((await Send(client, new("UserPromptSubmit", setup.Project.Root, "e", "1", "Wayfinding"))).Receipt);
        }
    }

    [Fact]
    public async Task Conflict_expansion_reports_omitted_evidence_at_the_three_turn_limit()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "limits");
        using var client = Adapter(setup);
        await Capture(client, setup, "base", "Keep atmospheric scattering enabled.");
        var original = Assert.Single(await Timeline(owner, setup));
        foreach (var device in new[] { "phones", "tablets", "laptops" })
        {
            await Capture(client, setup, device, $"Disable it for {device}.");
            var source = (await Timeline(owner, setup)).First();
            (await owner.PostAsJsonAsync(Relation(setup, source.Id), new TurnRelation(Contradicts: original.Id))).EnsureSuccessStatusCode();
        }
        var result = await Fetch(client, await Send(client, new("UserPromptSubmit", setup.Project.Root, "query", "1", "Atmospheric scattering")));
        Assert.Equal(3, result.Evidence.Length);
        Assert.Contains("Opposing evidence omitted", result.Evidence.Single(e => e.Id == original.Id).Caution);
    }

    [Fact]
    public async Task Corrections_follow_old_search_terms_without_rewriting_source_turns_or_mixing_projects()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "renderer");
        using var client = Adapter(setup);
        var root = setup.Project.Root;
        File.WriteAllText(Path.Join(root, ".git", "HEAD"), new string('a', 40));
        await Capture(client, setup, "a", "Keep atmospheric scattering enabled.");
        await Capture(client, setup, "b", "Disable it for laptops.");
        var newer = (await Timeline(owner, setup)).First();
        var original = (await Timeline(owner, setup)).Last();
        var url = Relation(setup, newer.Id);
        var query = new ProjectEvent("UserPromptSubmit", root, "one", "1", "Atmospheric scattering");
        var prior = await Send(client, query);
        Assert.NotNull(prior.Receipt);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Relation(setup, original.Id), new TurnRelation(newer.Id))).StatusCode);
        (await owner.PostAsJsonAsync(url, new TurnRelation(Contradicts: original.Id))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Recall, new { prior.Receipt })).StatusCode);
        var conflict = await Fetch(client, await Send(client, query with { SessionId = "two" }));
        Assert.Equal(2, conflict.Evidence.Length);
        Assert.Contains(conflict.Evidence, e => e.Id == original.Id);
        Assert.Contains(conflict.Evidence, e => e.Id == newer.Id && e.Prompt == "Disable it for laptops.");
        Assert.All(conflict.Evidence, e =>
        {
            Assert.Contains("Unresolved conflict", e.Caution);
            Assert.DoesNotContain("omitted", e.Caution);
        });
        var reverse = await Fetch(client, await Send(client, new("UserPromptSubmit", root, "reverse", "1", "Disable laptops")));
        Assert.Contains(reverse.Evidence, e => e.Id == original.Id);
        Assert.Contains(reverse.Evidence, e => e.Id == newer.Id);
        (await owner.PostAsJsonAsync(url, new TurnRelation(original.Id))).EnsureSuccessStatusCode();
        File.WriteAllText(Path.Join(root, ".git", "HEAD"), new string('b', 40));
        var current = await Fetch(client, await Send(client, query with { SessionId = "three" }));
        var hit = Assert.Single(current.Evidence);
        Assert.Equal(newer.Id, hit.Id);
        Assert.Contains("correction", hit.Caution);
        Assert.Contains("Different Git revision", hit.Caution);
        Assert.Equal(original.Prompt, (await Timeline(owner, setup)).Single(t => t.Id == original.Id).Prompt);
        var unrelated = await Bind(owner, "other-renderer");
        using var other = Adapter(unrelated);
        await Capture(other, unrelated, "z", "Different advice");
        var otherId = Assert.Single(await Timeline(owner, unrelated)).Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Relation(unrelated, otherId), new TurnRelation(original.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/projects/{unrelated.Project.Id}/turns/{original.Id}")).StatusCode);
    }
}
