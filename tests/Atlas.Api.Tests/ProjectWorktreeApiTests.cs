using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectWorktreeTests
{
    private static HttpClient Agent(ProjectSetup setup)
    {
        var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(setup.AgentUrl) };
        client.DefaultRequestHeaders.Authorization = new("Bearer", setup.Token);
        return client;
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object request)
    {
        using var response = await client.PostAsJsonAsync(path, request);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Linked_checkout_shares_history_but_has_independent_grant_and_branch(bool existing)
    {
        var sha = Commit();
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        const string api = "/agent/v1/project/";
        var first = await Post<ProjectSetup>(owner, "/api/projects", new { name = "Solver", root = Source });
        var url = "/api/projects/" + first.Project.Id;
        await Post<Project>(owner, url + "/options", new { writable = true });
        using var main = Agent(first);
        var commit = await Post<CheckpointResult>(main, api + "checkpoint", new CheckpointRequest("empty", "baseline",
            Changes: [new("Solver", "measurement", "CPU baseline costs 8ms.", Basis: "Manual run")]));
        var pin = commit.Head;
        const string branch = "experiment";
        (await owner.PostAsJsonAsync(url + "/fork", new { name = branch, pin })).EnsureSuccessStatusCode();
        if (existing) Git(Source, "worktree", "add", "--detach", Target, sha);
        var second = await Post<ProjectSetup>(owner, url + "/worktree", new { root = Target, branch, pin, existing });
        Assert.NotEqual(first.Project.Id, second.Project.Id);
        Assert.NotEqual(first.Token, second.Token);
        Assert.False(second.Project.Writable);
        Assert.Equal(sha, (await GitBinding.ReadAsync(Target, default)).Revision);
        var linked = "/api/projects/" + second.Project.Id;
        using var experiment = Agent(second);
        var inherited = await Post<JsonElement>(experiment, api + "open", new { });
        Assert.Equal(pin, inherited.GetProperty("head").GetString());
        Assert.Equal(branch, inherited.GetProperty("branch").GetString());
        Assert.Contains("CPU baseline", inherited.GetRawText());
        var change = new CheckpointRequest(pin, "second-run", Changes: [new("Solver", "discovery", "Simd version loses mass.")]);
        Assert.False((await experiment.PostAsJsonAsync(api + "checkpoint", change)).IsSuccessStatusCode);
        await Post<Project>(owner, linked + "/options", new { writable = true, branch });
        var next = await Post<CheckpointResult>(experiment, api + "checkpoint", change);
        Assert.NotEqual(pin, next.Head);
        var mainOpen = await Post<JsonElement>(main, api + "open", new { });
        Assert.Equal(pin, mainOpen.GetProperty("head").GetString());
        Assert.DoesNotContain("loses mass", mainOpen.GetRawText());
        Assert.False((await main.PostAsJsonAsync(api + "read", new { pin = next.Head, specialist = "Solver" })).IsSuccessStatusCode);
        var shared = await Post<JsonElement>(owner, url + "/read", new { pin = next.Head, specialist = "Solver" });
        Assert.Contains("loses mass", shared.GetRawText());
        (await owner.PostAsJsonAsync(linked + "/pause", new { paused = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await experiment.PostAsJsonAsync(api + "open", new { })).StatusCode);
        Assert.Equal(pin, (await Post<JsonElement>(main, api + "open", new { })).GetProperty("head").GetString());
        (await owner.PostAsJsonAsync(linked + "/delete", new { })).EnsureSuccessStatusCode();
        Assert.True(Directory.Exists(Target));
        Assert.Equal(pin, (await Post<JsonElement>(main, api + "open", new { })).GetProperty("head").GetString());
    }
}
