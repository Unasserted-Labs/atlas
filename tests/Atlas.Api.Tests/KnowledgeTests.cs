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
        var checkpoint = path + "/checkpoint";
        var invalid = new CheckpointRequest("empty", "bad", Changes: [
            new("Main", "requirement", "Important"),
            new("Sub", "decision", "token=secret123", Parent: "Main")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(checkpoint, invalid)).StatusCode);
        Assert.Empty((await KnowledgeCall(owner, path + "/open", new {})).GetProperty("specialists").EnumerateArray());
        var change = new CheckpointRequest("empty", "author", Changes: [
            new("Main", "requirement", "Important"),
            new("Sub", "decision", "Choice", Parent: "Main", Paths: ["dir/file.cpp"])]);
        var other = change with { RetryKey = "other", Summary = "Alternative" };
        var results = await Task.WhenAll(owner.PostAsJsonAsync(checkpoint, change), owner.PostAsJsonAsync(checkpoint, other));
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.Conflict);
        var saved = await Assert.Single(results, x => x.IsSuccessStatusCode).Content.ReadFromJsonAsync<CheckpointResult>();
        var accepted = results[0].IsSuccessStatusCode ? change : other;
        var head = saved!.Head;
        Assert.Equal(head, (await KnowledgeCall(owner, checkpoint, accepted)).GetProperty("head").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(checkpoint, accepted with { Summary = "Different" })).StatusCode);
        var cycle = new CheckpointRequest(head, "back", Changes: [new("Main", "decision", "Loop", Parent: "Sub")]);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(checkpoint, cycle)).StatusCode);
        var updated = await KnowledgeCall(owner, checkpoint, new CheckpointRequest(head, "next",
            Changes: [new("Main", "discovery", "Fresh"), new("Sub", "discovery", "Moved", RenameTo: "Child")]));
        var topics = (await KnowledgeCall(owner, path + "/open", new {})).GetProperty("specialists").EnumerateArray().ToArray();
        Assert.NotEqual(topics.Single(t => t.GetProperty("name").GetString() == "Main").GetProperty("revision").GetString(),
            topics.Single(t => t.GetProperty("name").GetString() == "Child").GetProperty("parentRevision").GetString());
        using var agent = Adapter(project);
        var inherited = await KnowledgeCall(agent, "/agent/v1/project/read", new { specialist = "Child", parentDepth = 1 });
        Assert.Contains("Important", inherited.GetRawText());
        Assert.DoesNotContain("Fresh", inherited.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await agent.PostAsJsonAsync("/agent/v1/project/read",
            new { specialist = "Child", parentDepth = 2 })).StatusCode);
        var snapshot = await KnowledgeCall(owner, path + "/read", new { pin = head });
        Assert.DoesNotContain("Fresh", snapshot.GetRawText());
        Assert.Contains("Sub", snapshot.GetRawText());
        var diff = await KnowledgeCall(owner, path + "/history", new { from = head, to = updated.GetProperty("head") });
        Assert.Contains("Child", diff.GetProperty("changes").GetRawText());
    }

    [Fact]
    public async Task Competing_corrections_need_resolution_and_pins_cannot_read_future_or_sibling_content()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var grant = await Bind(owner, "cpu");
        using var client = Adapter(grant);
        var path = "/api/projects/" + grant.Project.Id;
        const string agent = "/agent/v1/project/";
        async Task<string> Save(string basis, string key, KnowledgeChange change) =>
            (await KnowledgeCall(owner, path + "/checkpoint", new CheckpointRequest(basis, key, Changes: [change]))).GetProperty("head").GetString()!;
        var first = await Save("empty", "init", new("Solver", "decision", "Use version 1"));
        var original = (await KnowledgeCall(owner, path + "/read", new {})).GetProperty("records")[0].GetProperty("id").GetString();
        await KnowledgeCall(owner, path + "/fork", new { name = "gpu", pin = first });
        var cpu = await Save(first, "cpu", new("Solver", "correction", "CPU", Supersedes: original));
        await KnowledgeCall(owner, path + "/options", new { branch = "gpu", writable = true });
        var gpu = await Save(first, "gpu", new("Solver", "correction", "GPU", Supersedes: original));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(agent + "read", new { pin = cpu })).StatusCode);
        await KnowledgeCall(owner, path + "/options", new { pin = first, writable = true, captureText = true });
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(agent + "history", new { from = cpu })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(agent + "find", new { pin = gpu })).StatusCode);
        Assert.DoesNotContain(cpu, (await KnowledgeCall(client, agent + "open", new {})).GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(agent + "checkpoint",
            new CheckpointRequest(first, "mutate", NoChange: true))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(agent + "recall", new { receipt = "bad" })).StatusCode);
        await KnowledgeCall(owner, path + "/options", new { branch = "main" });
        var request = new MergeRequest(cpu, "gpu", "merge", SourceHead: gpu);
        var conflict = await KnowledgeCall(owner, path + "/merge", request);
        Assert.Equal("Solver", conflict.GetProperty("conflicts")[0].GetString());
        var resolved = request with { Resolutions = new() { ["Solver"] = "theirs" } };
        var result = await KnowledgeCall(owner, path + "/merge", resolved);
        Assert.Equal(result.GetRawText(), (await KnowledgeCall(owner, path + "/merge", resolved)).GetRawText());
        var tip = (await KnowledgeCall(owner, path + "/history", new {})).GetProperty("commits")[0];
        Assert.Equal(2, tip.GetProperty("parents").GetArrayLength());
        var current = await KnowledgeCall(owner, path + "/read", new {});
        Assert.Equal("GPU", Assert.Single(current.GetProperty("records").EnumerateArray()).GetProperty("text").GetString());
        Assert.Contains("CPU", (await KnowledgeCall(owner, path + "/read", new { pin = cpu })).GetRawText());
    }

    [Fact]
    public async Task Back_merge_uses_the_newest_shared_parent_and_preserves_both_experiments()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var path = "/api/projects/" + (await Bind(owner, "backmerge")).Project.Id;
        async Task<string> Save(string head, string key) => (await KnowledgeCall(owner, path + "/checkpoint",
            new CheckpointRequest(head, key, Changes: [new("Physics", "measurement", key)]))).GetProperty("head").GetString()!;
        var first = await Save("empty", "baseline");
        await KnowledgeCall(owner, path + "/fork", new { name = "experiment", pin = first });
        var main = await Save(first, "cpu");
        await KnowledgeCall(owner, path + "/options", new { branch = "experiment" });
        var experiment = await Save(first, "gpu");
        var merged = await KnowledgeCall(owner, path + "/merge", new MergeRequest(experiment, "main", "update"));
        await KnowledgeCall(owner, path + "/options", new { branch = "main" });
        var latest = await Save(main, "simd");
        await KnowledgeCall(owner, path + "/merge", new MergeRequest(latest, "experiment", "return",
            SourceHead: merged.GetProperty("head").GetString()));
        var data = await KnowledgeCall(owner, path + "/read", new {});
        Assert.Equal(["baseline", "cpu", "gpu", "simd"], data.GetProperty("records").EnumerateArray()
            .Select(r => r.GetProperty("text").GetString()).Order().ToArray());
    }

    [Fact]
    public async Task Renaming_over_a_different_identity_cannot_silently_replace_two_topics()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var path = "/api/projects/" + (await Bind(owner, "rename")).Project.Id;
        async Task<string> Save(string head, string key, params KnowledgeChange[] changes) =>
            (await KnowledgeCall(owner, path + "/checkpoint", new CheckpointRequest(head, key, Changes: changes)))
                .GetProperty("head").GetString()!;
        var first = await Save("empty", "init", new KnowledgeChange("Physics", "decision", "original"));
        await KnowledgeCall(owner, path + "/fork", new { name = "experiment", pin = first });
        var main = await Save(first, "main", new("Physics", "decision", "change"), new("Solids", "decision", "second"));
        await KnowledgeCall(owner, path + "/options", new { branch = "experiment" });
        var other = await Save(first, "rename", new KnowledgeChange("Physics", "decision", "rename", RenameTo: "Solids"));
        await KnowledgeCall(owner, path + "/options", new { branch = "main" });
        using var response = await owner.PostAsJsonAsync(path + "/merge",
            new MergeRequest(main, "experiment", "merge", new() { ["Solids"] = "theirs" }, other));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(main, (await KnowledgeCall(owner, path + "/open", new {})).GetProperty("head").GetString());
    }
}
