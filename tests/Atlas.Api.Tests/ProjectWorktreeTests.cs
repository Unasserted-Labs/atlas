using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Tests;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectWorktreeTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory().FullName;
    private string Source => Path.Join(temp, "active repo");
    private string Target => Path.Join(temp, "earlier revision");

    private static string Git(string root, params string[] args) => GitFixture.Run(root, args);

    private string Commit(string format = "sha1")
    {
        Directory.CreateDirectory(Source);
        Git(Source, "init", "--template=", "--object-format=" + format);
        File.WriteAllText(Path.Join(Source, "solver"), "initial");
        File.WriteAllText(Path.Join(Source, ".gitattributes"), "solver filter=custom\n");
        Git(Source, "add", ".");
        Git(Source, "-c", "user.name=Atlas", "-c", "user.email=test@example.org", "commit", "-m", "baseline");
        return Git(Source, "rev-parse", "HEAD");
    }

    [Theory]
    [InlineData("sha1")]
    [InlineData("sha256")]
    public async Task Reads_and_saves_preserve_head_refs_index_and_unrelated_working_files(string format)
    {
        var before = Commit(format);
        // A remnant from an older client is inert, even if it points to an unrelated commit.
        var archived = Git(Source, "commit-tree", "HEAD^{tree}", "-m", "Private checkpoint");
        Git(Source, "update-ref", "refs/atlas/example/main", archived);
        File.WriteAllText(Path.Join(Source, "solver"), "staged");
        Git(Source, "add", "solver");
        File.WriteAllText(Path.Join(Source, "solver"), "dirty");
        File.WriteAllText(Path.Join(Source, "untracked"), "draft");
        var index = Path.Join(Source, ".git", "index");
        var staged = File.ReadAllBytes(index);
        var refs = Git(Source, "for-each-ref");
        var head = File.ReadAllBytes(Path.Join(Source, ".git", "HEAD"));

        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var setup = await Post<ProjectSetup>(owner, "/api/projects", new { name = "Solver", root = Source });
        var route = "/api/projects/" + setup.Project.Id;
        using var agent = Agent(setup);
        var context = await Post<JsonElement>(agent, "/agent/v1/project/context", new { });
        Assert.Equal("empty", context.GetProperty("head").GetString());
        Assert.False(Directory.Exists(Path.Join(Source, ".atlas")));
        var version = await Post<SaveResult>(owner, route + "/save", new SaveRequest("empty", "record",
            Changes: [new("Solver", "fact", "Preserve units.")]));
        Assert.StartsWith("working-", version.Head);
        var history = await Post<JsonElement>(owner, route + "/history", new { });
        Assert.Empty(history.GetProperty("commits").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await agent.PostAsJsonAsync("/agent/v1/project/inspect",
            new { pin = archived, specialist = "Solver" })).StatusCode);
        Assert.Equal(refs, Git(Source, "for-each-ref"));
        Assert.Equal(head, File.ReadAllBytes(Path.Join(Source, ".git", "HEAD")));
        Assert.Equal(staged, File.ReadAllBytes(index));
        Assert.Equal(before, Git(Source, "rev-parse", "HEAD"));
        Assert.Equal("staged", Git(Source, "show", ":solver"));
        Assert.Equal("dirty", File.ReadAllText(Path.Join(Source, "solver")));
        Assert.Equal("draft", File.ReadAllText(Path.Join(Source, "untracked")));
        Assert.False(Path.Exists(Path.Join(Source, ".atlas", ".git")));

        var revision = ProjectContinuityTests.CommitAtlas(Source);
        Assert.Equal("staged", Git(Source, "show", ":solver"));
        var saved = await Post<JsonElement>(agent, "/agent/v1/project/inspect", new { pin = revision, specialist = "Solver" });
        Assert.Contains("Preserve units.", saved.GetRawText());
        Assert.Equal(archived, Git(Source, "rev-parse", "refs/atlas/example/main"));
    }

    [Fact]
    public async Task Untrusted_revision_names_cannot_be_passed_to_git_as_commands_or_paths()
    {
        var first = Commit();
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var setup = await Post<ProjectSetup>(owner, "/api/projects", new { name = "Solver", root = Source });
        var blob = Git(Source, "rev-parse", "HEAD:solver");
        foreach (var pin in new[] { "HEAD", first[..12], "--help", new string('f', 40), blob, ":solver" })
        {
            var response = await owner.PostAsJsonAsync($"/api/projects/{setup.Project.Id}/read", new { pin });
            Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound,
                await response.Content.ReadAsStringAsync());
        }
    }

    public void Dispose() => AtlasFactory.RemoveFixture(temp);
}
