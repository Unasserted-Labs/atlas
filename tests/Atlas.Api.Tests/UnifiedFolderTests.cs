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
        var original = Path.Join(root, ".atlas", "records", Seating.Id + ".md");
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(original, mode);
        var link = new SaveRequest(head, "link", Changes: [new("Capacity", "link", "", LinkId: Seating.Id)]);
        await KnowledgeCall(owner, route + "/save", link);
        if (!OperatingSystem.IsWindows()) Assert.Equal(mode, File.GetUnixFileMode(original));
        var row = store.ReadAll().Single(r => r.Id == Seating.Id);
        Assert.Equal(Seating.Body, row.Body);
        Assert.Equal(2, row.Specialists!.Length);
        Assert.Equal(new[] { "Bookings", "Capacity" }, store.ReadSpecialists().Select(x => x.Name).Order());
        Assert.Equal(2, (await KnowledgeCall(owner, folder + "/open", new { })).GetProperty("records").GetArrayLength());
        using var agent = Adapter(setup);
        Assert.Contains(Seating.Body, (await KnowledgeCall(agent, Route + "context", new { task = "capacity" })).GetRawText());
    }

    [Fact]
    public async Task Copied_folder_stays_file_only_and_global_correction_supersedes_inferred_scope()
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
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
        using var agent = Adapter(setup);
        var context = await KnowledgeCall(agent, Route + "context", new { task = "quoting" });
        Assert.Equal("updated", Assert.Single(context.GetProperty("records").EnumerateArray()).GetProperty("id").GetString());
        await KnowledgeCall(owner, route + "/save", new SaveRequest(context.GetProperty("head").GetString()!,
            "later", Changes: [new("Venue", "procedure", "Check parking.")]));
        Assert.Equal(3, store.ReadAll().Count);
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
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
        var first = await KnowledgeCall(owner, route + "/save", new SaveRequest("empty", "initial",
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
                new SaveRequest(head, "blocked", Changes: [forbidden]))).StatusCode);
        await KnowledgeCall(agent, Route + "contribute", new SaveRequest(head, "try",
            Changes: [new("Birds", "correction", "Prefer heron.", Supersedes: id)]));
        var draft = store.ReadAll().Single(l => l.Status == "proposed");
        foreach (var action in new[] { "/find", "/read" })
        {
            var accepted = await KnowledgeCall(owner, route + action, new { query = "heron" });
            Assert.Empty(accepted.GetProperty("records").EnumerateArray());
            var explicitRead = await KnowledgeCall(owner, route + action, new { id = draft.Id });
            Assert.Equal("proposed", Assert.Single(explicitRead.GetProperty("records").EnumerateArray())
                .GetProperty("reviewStatus").GetString());
        }
        Assert.DoesNotContain("Prefer heron.", (await KnowledgeCall(agent, Route + "context", new { task = "egret" })).GetRawText());
        await KnowledgeCall(owner, folder + "/review", new { draft.Id, version = Store.Version(draft), status = "rejected" });
        var current = await KnowledgeCall(agent, Route + "context", new { task = "egret" });
        Assert.Contains("Choose egret.", current.GetRawText());
        await KnowledgeCall(owner, route + "/save", new SaveRequest(current.GetProperty("head").GetString()!,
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
        var pinned = CommitAtlas(root);
        new Store(root).RemoveDependency("venue", dependency.Digest);
        var current = await KnowledgeCall(agent, Route + "context", new { task = "capacity", facts = new { venue = "hall" } });
        Assert.Empty(current.GetProperty("records").EnumerateArray());
        var prior = await KnowledgeCall(agent, Route + "context", new { pin = pinned, task = "capacity", facts = new { venue = "hall" } });
        Assert.Contains(Seating.Body, prior.GetRawText());
    }

    [Fact]
    public async Task Nested_folder_reads_only_its_own_git_history_and_rejects_edits_based_on_stale_files()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var workspace = Directory.CreateDirectory(Path.Join(directory, "workspace")).FullName;
        ExpertiseGit(workspace, "init", "--template=", "-b", "main");
        var root = Directory.CreateDirectory(Path.Join(workspace, "North wing")).FullName;
        var setup = (await KnowledgeCall(owner, "/api/projects", new { name = "Museum", root, writable = true }))
            .Deserialize<ProjectSetup>(JsonSerializerOptions.Web)!;
        using var agent = Adapter(setup);
        var save = new SaveRequest("empty", "local", Changes: [new("Bookings", "fact", "Limit is 60 persons.")]);
        var first = await KnowledgeCall(owner, $"/api/projects/{setup.Project.Id}/save", save);
        Assert.False(Path.Exists(Path.Join(root, ".git")));
        var revision = CommitAtlas(root, "North policy");
        var other = Directory.CreateDirectory(Path.Join(workspace, "South")).FullName;
        var south = new Store(other);
        south.Init();
        south.Save(Seating);
        CommitAtlas(other, "Unrelated policy");
        var commits = (await KnowledgeCall(agent, Route + "history", new { })).GetProperty("commits");
        var entry = Assert.Single(commits.EnumerateArray());
        Assert.Equal(revision, entry.GetProperty("id").GetString());
        Assert.Equal("North policy", entry.GetProperty("summary").GetString());

        var markdown = Assert.Single(Directory.GetFiles(Path.Join(root, ".atlas", "records"), "*.md"));
        var edit = File.ReadAllText(markdown).Replace("60 persons", "45 persons");
        File.WriteAllText(markdown, edit);
        var stale = save with { ExpectedHead = first.GetProperty("head").GetString()!, RetryKey = "stale" };
        Assert.Equal(HttpStatusCode.Conflict, (await agent.PostAsJsonAsync(Route + "contribute", stale)).StatusCode);
        Assert.Equal(edit, File.ReadAllText(markdown));
        var current = await KnowledgeCall(agent, Route + "inspect", new { specialist = "Bookings" });
        Assert.Contains("45 persons", current.GetRawText());
        var previous = await KnowledgeCall(agent, Route + "inspect", new { specialist = "Bookings", pin = revision });
        Assert.Contains("60 persons", previous.GetRawText());
        Assert.Empty(ExpertiseGit(workspace, "for-each-ref", "refs/atlas/"));
        Assert.Empty(ExpertiseGit(workspace, "diff", "--cached", "--name-only"));
    }
}
