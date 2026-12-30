using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    [Fact]
    public async Task Linking_a_scope_only_lesson_materializes_both_specialists_without_dropping_existing_data()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "link");
        var root = setup.Project.Root;
        var folder = await SelectFolder(owner, root, true);
        var route = "/api/projects/" + setup.Project.Id;
        var store = new Store(root);
        store.Save(Seating with { Status = "accepted" });
        store.Save(Seating with { Id = "long", Scope = new string('S', 150) });
        var head = (await KnowledgeCall(owner, route + "/tip", new { })).GetProperty("head").GetString()!;
        var link = new CheckpointRequest(head, "link", Changes: [new("Capacity", "link", "", LinkId: Seating.Id)]);
        await KnowledgeCall(owner, route + "/checkpoint", link);
        var row = store.ReadAll().Single(r => r.Id == Seating.Id);
        Assert.Equal(Seating.Body, row.Body);
        Assert.Equal(2, row.Specialists!.Length);
        Assert.Equal(new[] { "Bookings", "Capacity" }, store.ReadSpecialists().Select(x => x.Name).Order());
        Assert.Equal(2, (await KnowledgeCall(owner, folder + "/open", new { })).GetProperty("records").GetArrayLength());
        using var agent = Adapter(setup);
        Assert.Contains(Seating.Body, (await KnowledgeCall(agent, Route + "context", new { task = "capacity" })).GetRawText());
    }

    [Fact]
    public async Task Copied_folder_stays_file_only_until_connection_and_global_correction_supersedes_inferred_scope()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("Copied");
        var store = new Store(root);
        store.Save(Seating with { Status = "accepted" });
        store.SaveSpecialist(new("other", "Other", "", [], []));
        store.Save(Seating with { Id = "updated", Status = "accepted", Kind = "correction",
            Specialists = ["other"], Body = "Check the fire code.", Supersedes = Seating.Id });
        await SelectFolder(owner, root);
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
        var setup = (await KnowledgeCall(owner, "/api/projects", new { name = "Copied", root }))
            .Deserialize<ProjectSetup>(System.Text.Json.JsonSerializerOptions.Web)!;
        var route = "/api/projects/" + setup.Project.Id;
        Assert.DoesNotContain("records/", ExpertiseGit(root, "ls-tree", "-r", "HEAD"));
        using var agent = Adapter(setup);
        var context = await KnowledgeCall(agent, Route + "context", new { task = "quoting" });
        Assert.Equal("updated", Assert.Single(context.GetProperty("records").EnumerateArray()).GetProperty("id").GetString());
        await KnowledgeCall(owner, route + "/checkpoint", new CheckpointRequest(context.GetProperty("head").GetString()!,
            "later", Changes: [new("Venue", "procedure", "Check parking.")]));
        Assert.Equal(3, store.ReadAll().Count);
    }

    [Fact]
    public async Task A_proposal_cannot_rewrite_reviewed_memberships_and_rejecting_a_correction_allows_another_attempt()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "review");
        var root = setup.Project.Root;
        ExpertiseGit(root, "-c", "user.name=Test", "-c", "user.email=test@example.org", "commit", "--allow-empty", "-m", "Source");
        var route = "/api/projects/" + setup.Project.Id;
        await ConfigureHost(owner, setup, new { writable = true });
        var first = await KnowledgeCall(owner, route + "/checkpoint", new CheckpointRequest("empty", "initial",
            Changes: [new("Birds", "decision", "Choose egret.")]));
        var folder = await SelectFolder(owner, root);
        var store = new Store(root);
        var id = Assert.Single(store.ReadAll()).Id;
        var head = first.GetProperty("head").GetString()!;
        Assert.Contains("Choose egret.", (await KnowledgeCall(owner, folder + "/consult", new { task = "egret" })).GetRawText());
        using var agent = Adapter(setup);
        foreach (var forbidden in new KnowledgeChange[] {
            new("Other", "link", "", LinkId: id), new("Birds", "procedure", "Move", RenameTo: "Animals") })
            Assert.Equal(HttpStatusCode.BadRequest, (await agent.PostAsJsonAsync(Route + "contribute",
                new CheckpointRequest(head, "blocked", Changes: [forbidden]))).StatusCode);
        await KnowledgeCall(agent, Route + "contribute", new CheckpointRequest(head, "try",
            Changes: [new("Birds", "correction", "Prefer heron.", Supersedes: id)]));
        var draft = store.ReadAll().Single(l => l.Status == "proposed");
        Assert.DoesNotContain("Prefer heron.", (await KnowledgeCall(agent, Route + "context", new { task = "egret" })).GetRawText());
        await KnowledgeCall(owner, folder + "/review", new { draft.Id, version = Store.Version(draft), status = "rejected" });
        var current = await KnowledgeCall(agent, Route + "context", new { task = "egret" });
        Assert.Contains("Choose egret.", current.GetRawText());
        await KnowledgeCall(owner, route + "/checkpoint", new CheckpointRequest(current.GetProperty("head").GetString()!,
            "retry", Changes: [new("Other", "link", "", LinkId: id), new("Birds", "correction", "Use ibis.", Supersedes: id)]));
        Assert.Equal(2, store.ReadAll().Single(l => l.Status == "accepted").Specialists!.Length);
        Assert.Contains("Use ibis.", (await KnowledgeCall(agent, Route + "context", new { task = "egret" })).GetRawText());
    }

    [Fact]
    public async Task Pinned_dependency_offline_respects_the_same_conditions_in_mcp_and_folder_consult()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "consumer");
        var root = setup.Project.Root;
        var folder = await SelectFolder(owner, root, true);
        var source = Directory.CreateDirectory(Path.Join(directory, "publisher")).FullName;
        var store = new Store(source);
        store.Init();
        store.Save(Seating with { Status = "accepted", When = new() { ["venue"] = ["hall"] } });
        ExpertiseGit(source, "add", ".atlas");
        ExpertiseGit(source, "-c", "user.name=Test", "-c", "user.email=test@example.org", "commit", "-m", "Publish");
        var dependency = new Store(root).AddDependency("venue", source, "HEAD");
        Directory.Move(source, source + "-offline");
        using var agent = Adapter(setup);
        foreach (var (client, path) in new[] { (agent, Route + "context"), (owner, folder + "/consult") })
        {
            var missing = await KnowledgeCall(client, path, new { task = "capacity" });
            Assert.DoesNotContain(Seating.Body, missing.GetRawText());
            var known = await KnowledgeCall(client, path, new { task = "capacity", facts = new { venue = "hall" } });
            Assert.Contains($"venue@{dependency.Revision}#seating", known.GetRawText());
            Assert.Contains(Seating.Body, known.GetRawText());
        }
    }
}
