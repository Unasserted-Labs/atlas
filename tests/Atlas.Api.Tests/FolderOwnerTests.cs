using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed partial class FolderOwnerTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("atlas-owner-").FullName;
    private string Data => Path.Join(directory, "atlas");

    public void Dispose() => AtlasFactory.RemoveFixture(directory);

    private static string ExpertiseGit(string path, params string[] args) => Atlas.Tests.GitFixture.Run(path, args);

    private static async Task<JsonElement> KnowledgeCall(HttpClient client, string path, object input)
    {
        using var response = await client.PostAsJsonAsync(path, input);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private const string Folders = "/api/folders";
    private static readonly Lesson Seating = new("seating", "procedure", "Bookings", "Choose a seating plan",
        "Check the layout before quoting a capacity.", "Venue handbook", "interview");

    private static async Task<JsonElement[]> ListFolders(HttpClient owner) =>
        (await owner.GetFromJsonAsync<JsonElement>(Folders)).GetProperty("folders").EnumerateArray().ToArray();

    private static async Task<string> SelectFolder(HttpClient owner, string root, bool initialize = false)
    {
        var result = await KnowledgeCall(owner, Folders, new { root, initialize });
        Assert.False(result.GetProperty("needsInit").GetBoolean());
        return Folders + "/" + result.GetProperty("folder").GetProperty("id").GetString();
    }

    private string PlainStore(string name)
    {
        var root = Path.Join(directory, name);
        var store = Directory.CreateDirectory(Path.Join(root, ".atlas"));
        File.WriteAllText(Path.Join(store.FullName, "atlas.json"), """{"schema":1}""");
        return root;
    }

    [Fact]
    public async Task Folder_bookmarks_open_the_original_files_without_setup_and_survive_restart()
    {
        var first = PlainStore("Venue handbook");
        var guide = Path.Join(first, "AGENTS.md");
        File.WriteAllText(guide, "Custom guide");
        var second = PlainStore("Second");
        var store = new Store(first);
        store.Save(Seating);
        string route;
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            route = await SelectFolder(owner, Path.Join(first, ".atlas"));
            await SelectFolder(owner, second);
            Assert.Equal(route, await SelectFolder(owner, first + Path.DirectorySeparatorChar, initialize: true));
            var folders = await ListFolders(owner);
            Assert.Equal(new[] { first, second }, folders.Select(f => f.GetProperty("root").GetString()));
            Assert.Equal("Venue handbook", folders[0].GetProperty("name").GetString());
            Assert.False(Directory.Exists(Path.Join(first, ".git")));
            Assert.False(File.Exists(Path.Join(first, ".atlas", "README.md")));
            Assert.Equal("Custom guide", File.ReadAllText(guide));
            var file = Path.Join(Data, "expertise", "folders.json");
            Assert.DoesNotContain(Seating.Body, File.ReadAllText(file));
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }

        using var restarted = new AtlasFactory(Data);
        using var client = restarted.CreateClient();
        Assert.False(Directory.Exists(Path.Join(Data, "expertise", "projects")));
        var updated = Seating with { Body = "Changed in an editor." };
        store.Save(updated, Store.Version(Seating));
        var page = await KnowledgeCall(client, route + "/open", new { });
        var row = Assert.Single(page.GetProperty("records").EnumerateArray());
        Assert.Equal(updated, row.GetProperty("lesson").Deserialize<Lesson>(JsonSerializerOptions.Web));
        Assert.Equal(Store.Version(updated), row.GetProperty("version").GetString());
        await KnowledgeCall(client, route + "/remove", new { });
        Assert.Equal(updated, Assert.Single(store.ReadAll()));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(route + "/open", new { })).StatusCode);
        var other = Assert.Single(await ListFolders(client));
        Directory.Move(second, second + "-moved");
        var missing = Folders + "/" + other.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(missing + "/open", new { })).StatusCode);
        await KnowledgeCall(client, missing + "/remove", new { });
        Assert.False(Directory.Exists(second));
        Assert.Empty(await ListFolders(client));
    }

    [Fact]
    public async Task Folder_confirmation_names_the_subject_and_creates_only_local_store_metadata_in_new_history()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var placeholder = Directory.CreateDirectory(Path.Join(directory, ".git")).FullName;
        var root = Directory.CreateDirectory(Path.Join(directory, "Venue")).FullName;
        var selected = Directory.CreateDirectory(Path.Join(root, ".atlas")).FullName;
        File.WriteAllText(Path.Join(root, ".gitignore"), ".atlas/\n");
        File.WriteAllText(Path.Join(root, "unrelated.txt"), "Unrelated");
        var preview = await KnowledgeCall(owner, Folders, new { root = selected });
        Assert.True(preview.GetProperty("needsInit").GetBoolean());
        Assert.Equal(root, preview.GetProperty("root").GetString());
        Assert.Empty(Directory.EnumerateFileSystemEntries(selected));
        var result = await KnowledgeCall(owner, Folders, new { root = selected, initialize = true });
        Assert.Contains("ignore", result.GetProperty("warning").GetString());
        Assert.Empty(Directory.EnumerateFileSystemEntries(placeholder));
        Assert.Equal(new[] { ".atlas/.gitignore", ".atlas/README.md", ".atlas/atlas.json" },
            ExpertiseGit(root, "ls-files").ReplaceLineEndings("\n").Split('\n'));
        Assert.False(Directory.Exists(Path.Join(root, ".codex")));
        Assert.False(Directory.Exists(Path.Join(Data, "expertise", "projects")));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/projects")).StatusCode);
    }

    [Fact]
    public async Task Folder_initialization_requires_confirmation_and_reuses_the_containing_index_and_history()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var checkout = Directory.CreateDirectory(Path.Join(directory, "checkout")).FullName;
        var root = Directory.CreateDirectory(Path.Join(checkout, "Museum")).FullName;
        string Git(params string[] args) => ExpertiseGit(checkout,
            ["-c", "user.name=Fixture", "-c", "user.email=fixture@localhost", "-c", "commit.gpgSign=false", ..args]);
        Git("init", "-b", "main");
        File.WriteAllText(Path.Join(checkout, "unrelated"), "Pending");
        Git("add", "unrelated");
        Assert.True((await KnowledgeCall(owner, Folders, new { root })).GetProperty("needsInit").GetBoolean());
        Assert.Empty(Directory.EnumerateFileSystemEntries(root));
        Assert.Empty(await ListFolders(owner));
        var route = await SelectFolder(owner, root, initialize: true);
        Assert.Contains("ATLAS expertise", File.ReadAllText(Path.Join(root, "AGENTS.md")));
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
        Assert.Equal("unrelated", Git("diff", "--cached", "--name-only"));
        async Task<JsonElement[]> History() =>
            (await KnowledgeCall(owner, route + "/history", new { })).GetProperty("commits").EnumerateArray().ToArray();
        Assert.Empty(await History());
        new Store(root).Save(Seating);
        Git("add", "Museum/.atlas");
        Git("commit", "--only", "-m", "Add the venue handbook", "--", "Museum/.atlas");
        var revision = Git("rev-parse", "HEAD");
        Git("commit", "-m", "Unrelated change");
        var head = Git("rev-parse", "HEAD");
        var commit = Assert.Single(await History());
        Assert.Equal(revision, commit.GetProperty("revision").GetString());
        Assert.Equal("Add the venue handbook", commit.GetProperty("summary").GetString());
        Assert.True(DateTimeOffset.TryParse(commit.GetProperty("date").GetString(), out _));
        var revised = Seating with { Body = "Edited outside Desktop." };
        new Store(root).Save(revised, Store.Version(Seating));
        var open = route + "/open";
        var page = await KnowledgeCall(owner, open, new { at = revision, id = Seating.Id });
        var row = Assert.Single(page.GetProperty("records").EnumerateArray());
        Assert.Equal(Seating.Body, row.GetProperty("lesson").GetProperty("body").GetString());
        var absent = await KnowledgeCall(owner, open, new { at = revision, id = "missing" });
        Assert.Equal(0, absent.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(open, new { at = "HEAD" })).StatusCode);
        Assert.Equal(revised, Assert.Single(new Store(root).ReadAll()));
        Assert.Equal(head, Git("rev-parse", "HEAD"));
        Assert.Empty(Git("diff", "--cached", "--name-only"));
    }

    [Fact]
    public async Task Saves_are_immediately_usable_and_only_the_displayed_version_can_be_edited()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("book");
        var route = await SelectFolder(owner, root);
        var store = new Store(root);
        var save = route + "/save";
        async Task<string> Consult() => (await KnowledgeCall(owner, route + "/consult",
            new { task = "seating" })).GetProperty("context").GetString()!;
        var created = await KnowledgeCall(owner, save, new { lesson = Seating });
        var initial = Assert.Single(store.ReadAll());
        Assert.Equal(Seating with { Origin = "desktop" }, initial);
        Assert.False(created.TryGetProperty("status", out _));
        Assert.Contains(initial.Body, await Consult());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(save, new { lesson = Seating })).StatusCode);

        var external = initial with { Origin = "policy", EventId = "turn-2", Body = "Venue policy changed." };
        store.Save(external, Store.Version(initial));
        Assert.Contains(external.Body, await Consult());
        var amendment = Seating with { Body = "Use the latest seating plan." };
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(save,
            new { lesson = amendment, version = Store.Version(initial) })).StatusCode);
        Assert.Equal(external, Assert.Single(store.ReadAll()));
        var updated = await KnowledgeCall(owner, save, new { lesson = amendment, version = Store.Version(external) });
        var current = Assert.Single(store.ReadAll());
        Assert.Equal(external with { Body = amendment.Body }, current);
        Assert.Equal(current, updated.Deserialize<Lesson>(JsonSerializerOptions.Web));
        Assert.Contains(amendment.Body, await Consult());
        Assert.DoesNotContain("\"status\"", File.ReadAllText(Path.Join(root, ".atlas", "records", "seating.md")));
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
    }

    [Fact]
    public async Task Removed_routes_and_fields_cannot_put_obsolete_content_into_the_store()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("book");
        var route = await SelectFolder(owner, root);
        foreach (var action in new[] { "/propose", "/review" })
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(route + action, new { lesson = Seating })).StatusCode);
        var stale = new { Seating.Id, Seating.Kind, Seating.Scope, Seating.Title, Seating.Body,
            Seating.Evidence, Seating.Origin, status = "rejected" };
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route + "/save", new { lesson = stale })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route + "/open", new { status = "proposed" })).StatusCode);
        Assert.Empty(new Store(root).ReadAll());
    }

    [Fact]
    public async Task Folder_search_filters_and_paginates_after_inspecting_conflicts_across_the_store()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("book");
        var store = new Store(root);
        store.Save(Seating with { Key = "layout", Choice = "round" });
        for (var i = 0; i < 51; i++)
            store.Save(Seating with { Id = $"test-{i:00}", Title = "General advice", Body = $"Note {i}" });
        store.Save(Seating with { Id = "wedding", Title = "Private functions", Body = "Use the banquet table.",
            Key = "layout", Choice = "long" });
        var open = await SelectFolder(owner, root) + "/open";
        var first = await KnowledgeCall(owner, open, new { });
        Assert.Equal(53, first.GetProperty("total").GetInt32());
        Assert.Equal(50, first.GetProperty("records").GetArrayLength());
        var last = await KnowledgeCall(owner, open, new { offset = 50 });
        Assert.Equal(53, last.GetProperty("total").GetInt32());
        Assert.Equal(3, last.GetProperty("records").GetArrayLength());
        var page = await KnowledgeCall(owner, open, new { search = "quoting" });
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        var finding = page.GetProperty("findings").EnumerateArray().Single(f => f.GetProperty("id").GetString() == Seating.Id);
        Assert.Equal("conflict", finding.GetProperty("code").GetString());
        Assert.Contains("wedding", finding.GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(open, new { offset = -1 })).StatusCode);
    }

    [Fact]
    public async Task Folder_initialization_rejects_untrusted_paths_damaged_stores_and_nested_histories()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("sample");
        var store = Path.Join(root, ".atlas");
        var manifest = Path.Join(store, "atlas.json");
        var records = Directory.CreateDirectory(Path.Join(store, "records")).FullName;
        async Task Refuse(string path) => Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PostAsJsonAsync(Folders, new { root = path, initialize = true })).StatusCode);
        foreach (var path in new[] { "relative", "//server/drive", Path.Join(root, "..", "sample"),
            Path.Join(directory, "missing"), directory, Path.Join(Data, "expertise"), records })
            await Refuse(path);
        Directory.CreateDirectory(Path.Join(records, ".git"));
        await Refuse(store);
        Directory.Delete(Path.Join(records, ".git"));
        File.WriteAllText(manifest, """{"format":1}""");
        await Refuse(root);
        Assert.Equal("""{"format":1}""", File.ReadAllText(manifest));
        File.WriteAllText(manifest, """{"schema":1}""");
        File.WriteAllText(Path.Join(records, "broken.md"), "Unexpected content");
        await Refuse(root);
        File.Delete(manifest);
        await Refuse(root);
        Assert.False(File.Exists(manifest));
        Assert.False(File.Exists(Path.Join(root, "AGENTS.md")));
        Assert.False(Directory.Exists(Path.Join(root, ".git")));
        Assert.Empty(await ListFolders(owner));
    }

    [Fact]
    public async Task Folder_access_revalidates_replaced_directories_and_records_before_each_write()
    {
        if (OperatingSystem.IsWindows()) return; // Creating symbolic links can require elevation.
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("owned");
        var route = await SelectFolder(owner, root);
        var other = PlainStore("other");
        var outside = new Store(other);
        outside.Save(Seating);
        foreach (var name in new[] { "", ".atlas", Path.Join(".atlas", "records") })
        {
            var local = Directory.CreateDirectory(Path.Join(root, name)).FullName;
            var target = Path.Join(other, name);
            Directory.Move(local, local + "-original");
            Directory.CreateSymbolicLink(local, target);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Folders, new { root })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route + "/open", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route + "/save",
                new { lesson = Seating with { Id = "new", Body = "Another lesson." } })).StatusCode);
            Directory.Delete(local);
            Directory.Move(local + "-original", local);
        }
        var relative = Path.Join(".atlas", "records", "seating.md");
        File.CreateSymbolicLink(Path.Join(root, relative), Path.Join(other, relative));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route + "/save",
            new { lesson = Seating with { Body = "Changed" }, version = Store.Version(Seating) })).StatusCode);
        Assert.Equal(Seating, Assert.Single(outside.ReadAll()));
    }

    [Fact]
    public async Task Only_local_folder_requests_can_change_files()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var root = PlainStore("manual");
        var route = await SelectFolder(owner, root);
        foreach (var endpoint in new[] { "/api/projects", "/agent/v1/context", "/agent/v1/contribute", "/api/integrations" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(endpoint)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(endpoint, new { root })).StatusCode);
        }
        using var bearer = host.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", "retired");
        Assert.Equal(HttpStatusCode.Forbidden, (await bearer.GetAsync(Folders)).StatusCode);
        var save = route + "/save";
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await owner.PostAsync(save, new StringContent("{}"))).StatusCode);
        owner.DefaultRequestHeaders.Add("Origin", "https://example.org");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(save, new { lesson = Seating })).StatusCode);
        owner.DefaultRequestHeaders.Remove("Origin");
        owner.DefaultRequestHeaders.Add("Sec-Fetch-Site", "cross-site");
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(save, new { lesson = Seating })).StatusCode);
        owner.DefaultRequestHeaders.Remove("Sec-Fetch-Site");
        var records = Directory.CreateDirectory(Path.Join(root, ".atlas", "records")).FullName;
        Directory.CreateDirectory(Path.Join(records, ".git"));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(save, new { lesson = Seating })).StatusCode);
        Assert.Empty(Directory.EnumerateFiles(records));
        await KnowledgeCall(owner, route + "/remove", new { });
    }
}
