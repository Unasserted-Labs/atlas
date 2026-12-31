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
    public async Task Copied_folder_can_review_corrections_and_specialists_without_git()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("Copied");
        var store = new Store(root);
        var route = await SelectFolder(owner, root);
        await KnowledgeCall(owner, route + "/specialist", new { specialist = new Specialist("room", "Room", "", [], []) });
        var catalog = await KnowledgeCall(owner, route + "/catalog", new { });
        Assert.Equal("room", Assert.Single(catalog.GetProperty("specialists").EnumerateArray()).GetProperty("id").GetString());
        var original = Seating with { Status = "accepted", Specialists = ["room"] };
        store.Save(original);
        var fix = original with { Id = "updated", Status = "proposed", Kind = "correction",
            Body = "Check the fire code.", Supersedes = original.Id };
        async Task<string> Consult() => (await KnowledgeCall(owner, route + "/consult",
            new { task = "quoting", specialist = "room" })).GetProperty("context").GetString()!;
        Assert.Contains(original.Body, await Consult());
        await KnowledgeCall(owner, route + "/propose", new { lesson = fix });
        Assert.DoesNotContain(fix.Body, await Consult());
        var draft = store.ReadAll().Single(l => l.Id == fix.Id);
        await KnowledgeCall(owner, route + "/review", new { draft.Id, version = Store.Version(draft), status = "accepted" });
        var updated = await Consult();
        Assert.Contains(fix.Body, updated);
        Assert.DoesNotContain(original.Body, updated);
        var timeline = await KnowledgeCall(owner, route + "/history", new { });
        Assert.Empty(timeline.GetProperty("commits").EnumerateArray());
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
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
        store.Save(Seating with { Status = "accepted", When = new() { ["venue"] = ["hall"] } });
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
    public async Task Open_consult_and_review_follow_a_detached_worktree_and_preserve_git_and_local_settings(string format)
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
        await KnowledgeCall(owner, route + "/review", new { Seating.Id, status = "accepted", version = Store.Version(Seating) });
        Assert.Contains(Seating.Body, (await KnowledgeCall(owner, route + "/consult", new { task = "quoting" })).GetRawText());
        var previous = await KnowledgeCall(owner, route + "/open", new { at = head });
        Assert.Equal("proposed", Assert.Single(previous.GetProperty("records").EnumerateArray())
            .GetProperty("lesson").GetProperty("status").GetString());
        Assert.Equal("proposed", Assert.Single(new Store(repo).ReadAll()).Status);
        Assert.Equal("accepted", Assert.Single(new Store(root).ReadAll()).Status);
        Assert.Equal(index, Git("ls-files", "--stage"));
        Assert.Equal(refs, Git("show-ref", "--head"));
        Assert.Equal("staged then edited", File.ReadAllText(Path.Join(root, "unrelated")));
        Assert.Equal("custom local settings", File.ReadAllText(config));
        Assert.False(Path.Exists(Path.Join(root, ".atlas", ".git")));
        Assert.False(Path.Exists(Path.Join(Data, "expertise", "folder-connections")));
    }
}
