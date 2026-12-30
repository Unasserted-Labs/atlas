using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    [Fact]
    public async Task Portable_files_require_owner_opt_in_and_survive_removing_the_managed_project()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = Directory.CreateDirectory(Path.Join(directory, "handbook")).FullName;
        var setup = (await KnowledgeCall(owner, "/api/projects", new { name = "Handbook", root }))
            .Deserialize<ProjectSetup>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var path = "/api/projects/" + setup.Project.Id;
        var store = Path.Join(root, ".atlas");
        var guide = Path.Join(root, "AGENTS.md");
        File.WriteAllText(guide, "Keep this guide.\n");
        var original = await KnowledgeCall(owner, path + "/portable/open", new { });
        Assert.False(original.GetProperty("initialized").GetBoolean());
        Assert.False(Directory.Exists(store));
        using var agent = Adapter(setup);
        Assert.False((await agent.PostAsJsonAsync("/agent/v1/project/portable/init", new { })).IsSuccessStatusCode);
        Assert.False(Directory.Exists(store));
        Assert.Equal("created", (await KnowledgeCall(owner, path + "/portable/init", new { })).GetProperty("history").GetString());
        var initial = ExpertiseGit(root, "rev-parse", "HEAD");
        Assert.Equal("reused", (await KnowledgeCall(owner, path + "/portable/init", new { })).GetProperty("history").GetString());
        Assert.StartsWith("Keep this guide.", File.ReadAllText(guide));
        Assert.Equal(2, File.ReadAllText(guide).Split("<!-- atlas:1 -->").Length);
        var proposal = new { id = "museum", scope = "Loans", title = "Loan conditions", body = "Check humidity.", evidence = "Manual",
            status = "accepted" };
        var result = await KnowledgeCall(owner, path + "/portable/propose", proposal);
        Assert.Equal("proposed", result.GetProperty("status").GetString());
        Assert.False((await owner.PostAsJsonAsync(path + "/portable/propose", proposal)).IsSuccessStatusCode);
        var record = Assert.Single(new Store(root).ReadAll());
        Assert.Equal("proposed", record.Status);
        Assert.Empty(new Query(root).Context("humidity", 1024));
        new Contributions(root).Review(record.Id, "accepted", Store.Version(record));
        var found = await KnowledgeCall(owner, path + "/portable/open", new { search = "humidity" });
        Assert.Equal("accepted", Assert.Single(found.GetProperty("records").EnumerateArray()).GetProperty("status").GetString());
        Assert.Equal(initial, ExpertiseGit(root, "rev-parse", "HEAD"));
        Assert.Equal("", ExpertiseGit(root, "diff", "--cached", "--name-only"));
        Assert.NotEqual("empty", (await KnowledgeCall(owner, path + "/open", new { })).GetProperty("head").GetString());
        Assert.Contains("Check humidity.", (await KnowledgeCall(agent, Route + "context", new { task = "humidity" })).GetRawText());
        await KnowledgeCall(owner, path + "/delete", new { });
        Assert.Contains("Check humidity.", new Query(root).Context("humidity", 1024));
    }

    [Fact]
    public async Task Portable_setup_refuses_the_alternate_manifest_and_nested_worktrees_before_writing()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "existing");
        var path = "/api/projects/" + setup.Project.Id + "/portable";
        var store = Directory.CreateDirectory(Path.Join(setup.Project.Root, ".atlas")).FullName;
        var manifest = Path.Join(store, "atlas.json");
        File.WriteAllText(manifest, """{"format":1}""");
        Assert.False((await owner.PostAsJsonAsync(path + "/init", new { })).IsSuccessStatusCode);
        Assert.Equal("""{"format":1}""", File.ReadAllText(manifest));
        File.WriteAllText(manifest, """{"schema":1}""");
        Directory.CreateDirectory(Path.Join(store, "records", ".git"));
        Assert.False((await owner.PostAsJsonAsync(path + "/open", new { })).IsSuccessStatusCode);
        Assert.False((await owner.PostAsJsonAsync(path + "/init", new { })).IsSuccessStatusCode);
        Assert.False(File.Exists(Path.Join(setup.Project.Root, "AGENTS.md")));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_new_history_protects_managed_Codex_files_before_publication(bool overrideIgnore, bool useBookmark)
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        async Task<string> Register(string folder)
        {
            Directory.CreateDirectory(folder);
            var setup = await KnowledgeCall(owner, "/api/projects", new { name = Path.GetFileName(folder), root = folder });
            var path = "/api/projects/" + setup.GetProperty("project").GetProperty("id").GetString();
            Assert.True((await KnowledgeCall(owner, path + "/codex/install", new { })).GetProperty("configured").GetBoolean());
            return path;
        }
        var root = Path.Join(directory, "new");
        var parent = await Register(root);
        var child = await Register(Path.Join(root, "nested"));
        var route = useBookmark ? Folders : parent + "/portable/init";
        var input = new { root, initialize = true };
        if (overrideIgnore)
        {
            File.WriteAllText(Path.Join(root, ".gitignore"), "!/.codex/config.toml\n");
            Assert.False((await owner.PostAsJsonAsync(route, input)).IsSuccessStatusCode);
            Assert.False(Directory.Exists(Path.Join(root, ".git")));
            Assert.False(Directory.Exists(Path.Join(root, ".atlas")));
            Assert.Empty(await ListFolders(owner));
            return;
        }
        await KnowledgeCall(owner, route, input);
        Assert.DoesNotContain(".codex", ExpertiseGit(root, "status", "--porcelain", "-uall"));
        foreach (var project in new[] { child, parent })
        {
            var status = await owner.GetFromJsonAsync<JsonElement>(project + "/codex");
            Assert.True(status.GetProperty("configured").GetBoolean());
            await KnowledgeCall(owner, project + "/codex/remove", new { });
        }
        Assert.DoesNotContain(".codex", ExpertiseGit(root, "ls-files"));
    }

    [Fact]
    public async Task A_prior_private_connection_does_not_grant_write_access_to_the_folder()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = Directory.CreateDirectory(Path.Join(directory, "old-connection")).FullName;
        var old = Directory.CreateDirectory(Path.Join(Data, "expertise", "connections")).FullName;
        var bindings = Path.Join(old, "bindings.json");
        var prior = JsonSerializer.Serialize(new[] { new { Project = new { Id = "private", Root = root,
            Name = "Old", Writable = true, Branch = "alternate" } } });
        File.WriteAllText(bindings, prior);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement>("/api/projects")).GetProperty("projects").EnumerateArray());
        var setup = (await KnowledgeCall(owner, "/api/projects", new { name = "New connection", root }))
            .Deserialize<ProjectSetup>(JsonSerializerOptions.Web)!;
        Assert.False(setup.Project.Writable);
        using var agent = Adapter(setup);
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.PostAsJsonAsync(Route + "contribute",
            new SaveRequest("empty", "forbidden", Changes: [new("Inventory", "decision", "No grant")]))).StatusCode);
        Assert.Equal(prior, File.ReadAllText(bindings));
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
    }

    [Fact]
    public async Task A_prototype_store_is_never_overwritten_during_initialization()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = Path.Join(directory, "prototype");
        var store = Directory.CreateDirectory(Path.Join(root, ".atlas", "knowledge")).FullName;
        var original = Path.Join(store, "original.json");
        File.WriteAllText(original, "original");
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/projects",
            new { root, name = "Prototype" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Folders,
            new { root, initialize = true })).StatusCode);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.False(File.Exists(Path.Join(root, "AGENTS.md")));
    }
}
