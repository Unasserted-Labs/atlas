using Atlas.Tests;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    private static string ExpertiseGit(string path, params string[] args) => GitFixture.Run(path, args);

    // Only an explicit user commit should turn a working version into a historical revision.
    internal static string CommitAtlas(string root, string subject = "Update lessons")
    {
        ExpertiseGit(root, "add", "--", ".atlas");
        ExpertiseGit(root, "commit", "-m", subject, "--", ".atlas");
        return ExpertiseGit(root, "rev-parse", "HEAD");
    }

    [Fact]
    public async Task Clone_reconstructs_shared_lessons_corrections_and_pins_without_local_state()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var first = await Bind(owner, "solver");
        var path = "/api/projects/" + first.Project.Id;
        var repo = first.Project.Root;
        async Task<string> Save(string current, string key, KnowledgeChange change) =>
            (await KnowledgeCall(owner, path + "/save", new SaveRequest(current, key, Changes: [change])))
                .GetProperty("head").GetString()!;
        var pin = await Save("empty", "original", new("Inventory", "failure", "Clamping stock alone permits overshipping",
            Basis: "3 became 5", AppliesWhen: "Overdraft", Check: "Recheck stock", Sources: ["tests/run.json"]));
        Assert.Empty(ExpertiseGit(repo, "for-each-ref"));
        Assert.False(File.Exists(Path.Join(repo, ".git", "index")));
        var original = (await KnowledgeCall(owner, path + "/read", new { })).GetProperty("records")[0].GetProperty("id").GetString();
        var linked = await Save(pin, "add", new("Shipping", "link", "", Parent: "Inventory", LinkId: original));
        var earlierRevision = CommitAtlas(repo, "Include shared guidance");
        var tip = await Save(linked, "fix", new("Inventory", "correction", "Cap both sides once", Supersedes: original));
        Assert.Equal(earlierRevision, ExpertiseGit(repo, "rev-parse", "HEAD"));
        Assert.Empty(ExpertiseGit(repo, "diff", "--cached", "--name-only"));
        Assert.Empty(ExpertiseGit(repo, "for-each-ref", "refs/atlas/"));
        Assert.False(Directory.Exists(Path.Join(repo, ".atlas", ".git")));
        var latest = CommitAtlas(repo, "Correct transfer");
        var clone = Path.Join(directory, "copy");
        ExpertiseGit(directory, "clone", "--no-local", repo, clone);
        Assert.Equal(latest, ExpertiseGit(clone, "rev-parse", "HEAD"));
        var files = ExpertiseGit(clone, "ls-files").Split('\n');
        Assert.DoesNotContain(".atlas/checkpoint.json", files);
        Assert.Equal(2, files.Count(p => p.StartsWith(".atlas/specialists/")));
        Assert.Equal(2, files.Count(p => p.StartsWith(".atlas/records/")));
        foreach (var file in files)
        {
            var json = File.ReadAllText(Path.Join(clone, file.TrimEnd()));
            Assert.DoesNotContain(first.Token, json);
            Assert.DoesNotContain(first.Project.Root, json);
            Assert.DoesNotContain(first.Project.Id, json);
        }
        await KnowledgeCall(owner, path + "/delete", new { });
        Assert.Equal(2, new Atlas.Portable.Store(repo).ReadAll().Count);
        var next = await KnowledgeCall(owner, "/api/projects", new { name = "Fresh", root = clone });
        var setup = next.Deserialize<ProjectSetup>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.False(setup.Project.Writable);
        Assert.NotEqual(first.Token, setup.Token);
        using var agent = Adapter(setup);
        var open = await KnowledgeCall(agent, "/agent/v1/project/context", new { });
        Assert.Equal(tip, open.GetProperty("head").GetString());
        Assert.False(open.TryGetProperty("repositoryPath", out _));
        Assert.Empty(ExpertiseGit(clone, "status", "--porcelain"));
        Assert.Empty(ExpertiseGit(clone, "for-each-ref", "refs/atlas/"));
        var log = await KnowledgeCall(agent, Route + "history", new { });
        Assert.Equal(new[] { latest, earlierRevision }, log.GetProperty("commits").EnumerateArray()
            .Select(row => row.GetProperty("id").GetString()));
        var read = await KnowledgeCall(agent, "/agent/v1/project/inspect", new { specialist = "Shipping" });
        var current = Assert.Single(read.GetProperty("records").EnumerateArray());
        Assert.Equal("Cap both sides once", current.GetProperty("text").GetString());
        var earlier = await KnowledgeCall(agent, "/agent/v1/project/inspect", new { specialist = "Shipping", pin = earlierRevision });
        Assert.Contains("Overdraft", earlier.GetRawText());
        Assert.Contains("Recheck stock", earlier.GetRawText());
        Assert.DoesNotContain("Cap both", earlier.GetRawText());
        var found = await KnowledgeCall(agent, "/agent/v1/project/search", new { query = "overdraft" });
        Assert.Equal("Cap both sides once", Assert.Single(found.GetProperty("records").EnumerateArray()).GetProperty("text").GetString());
        var linkedSearch = await KnowledgeCall(agent, Route + "search", new { query = "overshipping", specialist = "Shipping" });
        var match = Assert.Single(linkedSearch.GetProperty("records").EnumerateArray());
        Assert.Equal("Shipping", match.GetProperty("specialist").GetString());
        Assert.Equal(current.GetProperty("id").GetString(), match.GetProperty("id").GetString());
        Assert.Empty((await KnowledgeCall(agent, "/agent/v1/project/search", new { query = "lagoon" }))
            .GetProperty("records").EnumerateArray());
    }

    [Fact]
    public async Task Receipt_survives_restart_while_git_contains_no_local_acknowledgments()
    {
        var request = new SaveRequest("empty", "replay",
            Changes: [new("Architecture", "decision", "Use two passes")]);
        string path, original, tip;
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            path = "/api/projects/" + (await Bind(owner, "restart")).Project.Id;
            original = (await KnowledgeCall(owner, path + "/save", request)).GetProperty("head").GetString()!;
            tip = (await KnowledgeCall(owner, path + "/save", request with { ExpectedHead = original,
                RetryKey = "later", Changes = [new("Shipping", "measurement", "12 ms")] })).GetProperty("head").GetString()!;
        }
        using var next = new AtlasFactory(Data);
        using var client = next.CreateClient();
        Assert.Equal(original, (await KnowledgeCall(client, path + "/save", request)).GetProperty("head").GetString());
        var acknowledge = new SaveRequest(tip, "no-op", NoChange: true);
        Assert.True((await KnowledgeCall(client, path + "/save", acknowledge)).GetProperty("noChange").GetBoolean());
        var history = await KnowledgeCall(client, path + "/history", new { });
        Assert.Equal(tip, history.GetProperty("head").GetString());
        Assert.Empty(history.GetProperty("commits").EnumerateArray());
        foreach (var value in new[] { "/home/myname/input.txt", @"C:\temp\private.txt", "../secrets.txt" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(path + "/save",
                new SaveRequest(tip, "bad", Changes: [new("Private", "failure", "Rejected", Sources: [value])]))).StatusCode);
    }
}
