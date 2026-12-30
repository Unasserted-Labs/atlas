using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    private static async Task<JsonElement> KnowledgeCall(HttpClient client, string path, object input)
    {
        using var response = await client.PostAsJsonAsync(path, input);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Concurrent_publishes_retry_atomically_and_leave_no_partial_topic_on_validation_failure()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var project = await Bind(owner, "game");
        var path = "/api/projects/" + project.Project.Id;
        var save = path + "/save";
        var invalid = new SaveRequest("empty", "bad", Changes: [
            new("Main", "requirement", "Important"),
            new("Sub", "decision", "token=secret123", Parent: "Main")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(save, invalid)).StatusCode);
        Assert.Empty((await KnowledgeCall(owner, path + "/open", new {})).GetProperty("specialists").EnumerateArray());
        var change = new SaveRequest("empty", "author", Changes: [
            new("Main", "requirement", "Important"),
            new("Sub", "decision", "Choice", Parent: "Main", Paths: ["dir/file.cpp"])]);
        var other = change with { RetryKey = "other" };
        var results = await Task.WhenAll(owner.PostAsJsonAsync(save, change), owner.PostAsJsonAsync(save, other));
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.Conflict);
        var saved = await Assert.Single(results, x => x.IsSuccessStatusCode).Content.ReadFromJsonAsync<SaveResult>();
        var accepted = results[0].IsSuccessStatusCode ? change : other;
        var head = saved!.Head;
        Assert.Equal(head, (await KnowledgeCall(owner, save, accepted)).GetProperty("head").GetString());
        var mismatch = accepted with { Changes = [new("Main", "decision", "Different")] };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(save, mismatch)).StatusCode);
        var cycle = new SaveRequest(head, "back", Changes: [new("Main", "decision", "Loop", Parent: "Sub")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(save, cycle)).StatusCode);
        var revision = CommitAtlas(project.Project.Root);
        var updated = await KnowledgeCall(owner, save, new SaveRequest(head, "next",
            Changes: [new("Main", "discovery", "Fresh"), new("Sub", "discovery", "Moved", RenameTo: "Child")]));
        var topics = (await KnowledgeCall(owner, path + "/open", new {})).GetProperty("specialists").EnumerateArray().ToArray();
        Assert.Equal("Main", topics.Single(t => t.GetProperty("name").GetString() == "Child").GetProperty("parent").GetString());
        using var agent = Adapter(project);
        var inherited = await KnowledgeCall(agent, "/agent/v1/project/inspect", new { specialist = "Child", parentDepth = 1 });
        Assert.Contains("Important", inherited.GetRawText());
        Assert.Contains("Fresh", inherited.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await agent.PostAsJsonAsync("/agent/v1/project/inspect",
            new { specialist = "Child", parentDepth = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(path + "/read", new { pin = head })).StatusCode);
        var snapshot = await KnowledgeCall(owner, path + "/read", new { pin = revision });
        Assert.DoesNotContain("Fresh", snapshot.GetRawText());
        Assert.Contains("Sub", snapshot.GetRawText());
        var diff = await KnowledgeCall(owner, path + "/history", new { from = revision, to = updated.GetProperty("head") });
        Assert.Contains("Child", diff.GetProperty("changes").GetRawText());
    }

    [Fact]
    public async Task History_follows_the_checked_out_branch_and_rejects_sibling_revisions()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var grant = await Bind(owner, "cpu");
        using var client = Adapter(grant);
        var path = "/api/projects/" + grant.Project.Id;
        var root = grant.Project.Root;
        async Task<string> Save(string basis, string key, KnowledgeChange change) =>
            (await KnowledgeCall(owner, path + "/save", new SaveRequest(basis, key, Changes: [change]))).GetProperty("head").GetString()!;
        var first = await Save("empty", "init", new("Solver", "decision", "Use version 1"));
        var original = (await KnowledgeCall(owner, path + "/read", new { })).GetProperty("records")[0].GetProperty("id").GetString();
        var shared = CommitAtlas(root);
        await Save(first, "cpu", new("Solver", "correction", "CPU", Supersedes: original));
        var cpu = CommitAtlas(root);
        ExpertiseGit(root, "switch", "-c", "gpu", shared);
        await Save(first, "gpu", new("Solver", "correction", "GPU", Supersedes: original));
        var gpu = CommitAtlas(root);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Route + "inspect", new { pin = cpu, specialist = "Solver" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Route + "history", new { from = cpu })).StatusCode);
        Assert.DoesNotContain(cpu, (await KnowledgeCall(client, Route + "history", new { })).GetRawText());
        Assert.Contains("GPU", (await KnowledgeCall(client, Route + "inspect", new { specialist = "Solver" })).GetRawText());
        Assert.Contains("Use version 1", (await KnowledgeCall(client, Route + "inspect", new { specialist = "Solver", pin = shared })).GetRawText());
        ExpertiseGit(root, "switch", "main");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Route + "search", new { pin = gpu })).StatusCode);
        Assert.Contains("CPU", (await KnowledgeCall(owner, path + "/read", new { pin = cpu })).GetRawText());
        Assert.Empty(ExpertiseGit(root, "for-each-ref", "refs/atlas/"));
    }
}
