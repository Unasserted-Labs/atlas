using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Hosting;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed partial class FolderOwnerTests
{
    [Theory]
    [InlineData("--codex-hook")]
    [InlineData("--local-mcp")]
    [InlineData("--project-mcp")]
    [InlineData("--desktop-host")]
    [InlineData("store")]
    [InlineData("rotate")]
    [InlineData("init")]
    public void Retired_commands_cannot_start_a_listener(string option) =>
        Assert.Throws<ArgumentException>(() => LocalLaunchOptions.Parse([option]));

    [Fact]
    public async Task Copied_folder_uses_corrections_and_specialists_immediately_without_git()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("Copied");
        var store = new Store(root);
        var route = await SelectFolder(owner, root);
        await KnowledgeCall(owner, route + "/specialist", new { specialist = new Specialist("room", "Room", "", [], []) });
        var catalog = await KnowledgeCall(owner, route + "/catalog", new { });
        Assert.Equal("room", Assert.Single(catalog.GetProperty("specialists").EnumerateArray()).GetProperty("id").GetString());
        var original = Seating with { Specialists = ["room"] };
        store.Save(original);
        var fix = original with { Id = "updated", Kind = "correction",
            Body = "Check the fire code.", Supersedes = original.Id };
        async Task<string> Consult() => (await KnowledgeCall(owner, route + "/consult",
            new { task = "quoting", specialist = "room" })).GetProperty("context").GetString()!;
        Assert.Contains(original.Body, await Consult());
        await KnowledgeCall(owner, route + "/save", new { lesson = fix });
        var result = await KnowledgeCall(owner, route + "/open", new { id = original.Id, search = "quoting" });
        var previous = Assert.Single(result.GetProperty("records").EnumerateArray());
        Assert.Equal(fix.Id, previous.GetProperty("replacedBy").GetString());
        var updated = await Consult();
        Assert.Contains(fix.Body, updated);
        Assert.DoesNotContain(original.Body, updated);
        var timeline = await KnowledgeCall(owner, route + "/history", new { });
        Assert.Empty(timeline.GetProperty("commits").EnumerateArray());
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
    }

    [Fact]
    public async Task Published_dependency_pins_only_an_exact_target_and_keeps_imports_read_only()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var source = Directory.CreateDirectory(Path.Join(directory, "publisher")).FullName;
        var publisher = await SelectFolder(owner, source, initialize: true);
        const string url = "https://example.org/venue";
        var room = new Specialist("room", "Room", "", [], [], Source: url, CompatibleWith: ["east"]);
        await KnowledgeCall(owner, publisher + "/specialist", new { specialist = room });
        new Store(source).Save(Seating with { Specialists = ["room"] });
        ExpertiseGit(source, "add", ".atlas");
        ExpertiseGit(source, "commit", "-m", "Publish for the east wing");
        var revision = ExpertiseGit(source, "rev-parse", "HEAD");
        var consumer = await SelectFolder(owner, PlainStore("consumer"));
        var path = consumer + "/dependency";
        var draft = new { alias = "hall", source, revision, specialistId = "room", target = "east" };
        Assert.False((await owner.PostAsJsonAsync(path, draft with { target = "west" })).IsSuccessStatusCode);
        var pin = await KnowledgeCall(owner, path, draft);
        Assert.Equal(url, pin.GetProperty("source").GetString());
        Assert.Equal("east", pin.GetProperty("target").GetString());
        var catalog = await KnowledgeCall(owner, consumer + "/catalog", new { });
        Assert.Empty(catalog.GetProperty("specialists").EnumerateArray());
        var id = Assert.Single(catalog.GetProperty("pinnedSpecialists").EnumerateArray()).GetProperty("id").GetString();
        Assert.Equal($"hall@{revision}#room", id);
        var scoped = await KnowledgeCall(owner, consumer + "/consult", new { specialist = id, task = "capacity" });
        Assert.Contains(Seating.Body, scoped.GetProperty("context").GetString());
        var update = new { draft.alias, source, revision, update = true, expected = pin.GetProperty("digest").GetString() };
        Assert.False((await owner.PostAsJsonAsync(path, update with { expected = "stale" })).IsSuccessStatusCode);
        var kept = await KnowledgeCall(owner, path, update);
        Assert.Equal("east", kept.GetProperty("target").GetString());
        Assert.Equal("room", kept.GetProperty("specialistId").GetString());
    }

    [Fact]
    public async Task Pinned_dependency_works_offline_and_requires_the_matching_digest_to_remove()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("consumer");
        var folder = await SelectFolder(owner, root);
        var source = Directory.CreateDirectory(Path.Join(directory, "publisher")).FullName;
        var store = new Store(source);
        store.Init();
        store.Save(Seating with { When = new() { ["venue"] = ["hall"] } });
        ExpertiseGit(source, "add", ".atlas");
        ExpertiseGit(source, "commit", "-m", "Publish");
        var revision = ExpertiseGit(source, "rev-parse", "HEAD");
        var pin = await KnowledgeCall(owner, folder + "/dependency", new { alias = "venue", source, revision });
        Directory.Move(source, source + "-offline");
        var path = folder + "/consult";
        var missing = await KnowledgeCall(owner, path, new { task = "capacity" });
        Assert.DoesNotContain(Seating.Body, missing.GetRawText());
        var query = new { task = "capacity", facts = new { venue = "hall" } };
        var known = await KnowledgeCall(owner, path, query);
        Assert.Contains($"venue@{revision}#seating", known.GetRawText());
        Assert.Contains(Seating.Body, known.GetRawText());
        var unpin = folder + "/dependency/remove";
        Assert.False((await owner.PostAsJsonAsync(unpin, new { alias = "venue", expected = "wrong" })).IsSuccessStatusCode);
        await KnowledgeCall(owner, unpin, new { alias = "venue", expected = pin.GetProperty("digest").GetString() });
        Assert.DoesNotContain(Seating.Body, (await KnowledgeCall(owner, path, query)).GetRawText());
    }

    [Theory]
    [InlineData("sha1")]
    [InlineData("sha256")]
    public async Task Open_consult_and_save_follow_a_detached_worktree_and_preserve_git_and_local_settings(string format)
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var repo = PlainStore("checkout");
        ExpertiseGit(repo, "init", "--template=", "-b", "main", "--object-format=" + format);
        new Store(repo).Save(Seating);
        ExpertiseGit(repo, "add", ".atlas");
        ExpertiseGit(repo, "commit", "-m", "Handbook");
        ExpertiseGit(repo, "update-ref", "refs/atlas/old", "HEAD");
        var root = Path.Join(directory, "worktree");
        ExpertiseGit(repo, "worktree", "add", "--detach", root);
        string Git(params string[] args) => ExpertiseGit(root, args);
        var config = Path.Join(Directory.CreateDirectory(Path.Join(root, ".codex")).FullName, "config.toml");
        File.WriteAllText(config, "custom local settings");
        File.WriteAllText(Path.Join(root, "unrelated"), "staged");
        Git("add", "unrelated");
        File.AppendAllText(Path.Join(root, "unrelated"), " then edited");
        var index = Git("ls-files", "--stage");
        var refs = Git("show-ref", "--head");
        var head = Git("rev-parse", "HEAD");
        var route = await SelectFolder(owner, root);
        var timeline = await KnowledgeCall(owner, route + "/history", new { });
        Assert.Equal(head, Assert.Single(timeline.GetProperty("commits").EnumerateArray()).GetProperty("revision").GetString());
        var edit = Seating with { Body = "Check the worktree seating plan." };
        await KnowledgeCall(owner, route + "/save", new { lesson = edit, version = Store.Version(Seating) });
        Assert.Contains(edit.Body, (await KnowledgeCall(owner, route + "/consult", new { task = "seating" })).GetRawText());
        var previous = await KnowledgeCall(owner, route + "/open", new { at = head });
        Assert.Equal(Seating.Body, Assert.Single(previous.GetProperty("records").EnumerateArray())
            .GetProperty("lesson").GetProperty("body").GetString());
        Assert.Equal(Seating, Assert.Single(new Store(repo).ReadAll()));
        Assert.Equal(edit, Assert.Single(new Store(root).ReadAll()));
        Assert.Equal(index, Git("ls-files", "--stage"));
        Assert.Equal(refs, Git("show-ref", "--head"));
        Assert.Equal("staged then edited", File.ReadAllText(Path.Join(root, "unrelated")));
        Assert.Equal("custom local settings", File.ReadAllText(config));
        Assert.False(Path.Exists(Path.Join(root, ".atlas", ".git")));
        Assert.False(Path.Exists(Path.Join(Data, "expertise", "folder-connections")));
    }
}
