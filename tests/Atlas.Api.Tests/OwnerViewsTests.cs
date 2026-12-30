using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    [Fact]
    public async Task Owner_snapshot_keeps_shared_memberships_and_scope_at_one_pin_while_the_tip_advances()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "policies");
        var path = "/api/projects/" + setup.Project.Id;
        async Task<string> Save(string head, string key, KnowledgeChange change) =>
            (await KnowledgeCall(owner, path + "/save", new SaveRequest(head, key, Changes: [change])))
                .GetProperty("head").GetString()!;

        var rule = new KnowledgeChange("Privacy", "decision", "Persist local settings.", Decision: "profile",
            Outcome: "persist", When: new() { ["os"] = ["windows"] }, Origin: "Local policy");
        var first = await Save("empty", "rule", rule);
        var id = (await KnowledgeCall(owner, path + "/read", new { })).GetProperty("records")[0].GetProperty("id").GetString();
        var working = await Save(first, "share", new("Startup", "link", "", LinkId: id, Parent: "Privacy"));
        var pin = CommitAtlas(setup.Project.Root);
        var a = await KnowledgeCall(owner, path + "/snapshot", new { pin, limit = 1 });
        Assert.Equal(2, a.GetProperty("topics").GetArrayLength());
        var offset = a.GetProperty("nextOffset").GetInt32();
        Assert.Equal(1, offset);

        var tip = await Save(working, "fix", rule with { Kind = "correction", Supersedes = id, Text = "Reset on exit.", Outcome = "reset" });
        var b = await KnowledgeCall(owner, path + "/snapshot", new { pin, limit = 1, offset });
        Assert.Equal(pin, b.GetProperty("head").GetString());
        Assert.Equal(JsonValueKind.Null, b.GetProperty("nextOffset").ValueKind);
        Assert.Equal(JsonValueKind.Null, b.GetProperty("topics").ValueKind);
        var records = new[] { a, b }.Select(page => Assert.Single(page.GetProperty("records").EnumerateArray())).ToArray();
        Assert.Equal(["Privacy", "Startup"], records.Select(r => r.GetProperty("specialist").GetString()).Order());
        Assert.All(records, r =>
        {
            Assert.Equal(id, r.GetProperty("id").GetString());
            Assert.True(r.GetProperty("active").GetBoolean());
            Assert.Equal("persist", r.GetProperty("outcome").GetString());
            Assert.Equal("windows", r.GetProperty("when").GetProperty("os")[0].GetString());
        });
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(path + "/snapshot",
            new { pin = working, limit = 1, offset })).StatusCode);
        Assert.Equal(tip, (await KnowledgeCall(owner, path + "/tip", new { })).GetProperty("head").GetString());
        Assert.Equal(tip, (await KnowledgeCall(owner, path + "/tip", new { pin = "latest" })).GetProperty("head").GetString());
        var latest = await KnowledgeCall(owner, path + "/snapshot", new { pin = tip });
        Assert.Equal(4, latest.GetProperty("records").GetArrayLength());
        Assert.Equal(2, latest.GetProperty("records").EnumerateArray().Count(r => r.GetProperty("active").GetBoolean()));
        using var agent = Adapter(setup);
        foreach (var name in new[] { "snapshot", "tip", "evidence" })
            Assert.Equal(HttpStatusCode.NotFound, (await agent.PostAsJsonAsync(Route + name, new { })).StatusCode);
    }

    [Fact]
    public async Task Evidence_picker_checks_an_existing_file_in_the_approved_project_without_returning_its_contents()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var project = (await Bind(owner, "review")).Project;
        var route = "/api/projects/" + project.Id + "/evidence";
        var file = Path.Join(project.Root, "README");
        File.WriteAllText(file, "Private file contents");
        var ok = await KnowledgeCall(owner, route, new { path = "README" });
        Assert.True(ok.GetProperty("available").GetBoolean());
        Assert.Single(ok.EnumerateObject());

        File.WriteAllText(Path.Join(project.Root, "credentials.txt"), "private");
        await Bind(owner, "review/child");
        File.WriteAllText(Path.Join(project.Root, "child", "notes.txt"), "private");
        var invalid = new List<string> { file, "../README", "missing", "missing.txt", ".git/HEAD", "credentials.txt",
            "child", "child/notes.txt", "https://example.org/README" };
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(Path.Join(project.Root, "alias"), file);
            invalid.Add("alias");
        }
        foreach (var path in invalid)
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(route, new { path })).StatusCode);
    }
}
