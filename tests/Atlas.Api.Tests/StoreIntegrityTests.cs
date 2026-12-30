using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    [Fact]
    public async Task Registration_rejects_a_portable_clone_with_a_stale_link()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "source");
        var path = "/api/projects/" + setup.Project.Id;
        var repo = setup.Project.Root;
        Assert.Equal("false", ExpertiseGit(repo, "rev-parse", "--is-bare-repository"));

        var head = "empty";
        async Task Save(string key, KnowledgeChange change) =>
            head = (await KnowledgeCall(owner, path + "/checkpoint", new CheckpointRequest(head, key, Changes: [change])))
                .GetProperty("head").GetString()!;
        await Save("first", new("Inventory", "failure", "Loses stock"));
        var id = (await KnowledgeCall(owner, path + "/read", new { })).GetProperty("records")[0].GetProperty("id").GetString();
        await Save("link", new("Shipping", "link", "", LinkId: id));
        await Save("fix", new("Inventory", "correction", "Conserved", Supersedes: id));

        var clone = Path.Join(directory, "donor");
        ExpertiseGit(directory, "init", "-b", "main", clone);
        ExpertiseGit(clone, "fetch", "--no-tags", repo, head);
        ExpertiseGit(clone, "reset", "--hard", "FETCH_HEAD");
        var file = Directory.GetFiles(Path.Join(clone, ".atlas", "records"), "*.md")
            .Single(f => File.ReadAllText(f).Contains("Conserved"));
        var record = Atlas.Portable.Store.Parse(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));
        Assert.Equal(2, record.Specialists!.Length);
        File.WriteAllText(file, Atlas.Portable.Store.Render(record with { Specialists = [record.Specialists[0]] }));
        ExpertiseGit(clone, "-c", "user.name=Fixture", "-c", "user.email=test@example.org", "commit", "-am", "Incomplete link");

        var root = Directory.CreateDirectory(Path.Join(directory, "target")).FullName;
        ExpertiseGit(root, "init", "-b", "main");
        var result = await owner.PostAsJsonAsync("/api/projects", new { name = "Copy", root, clonePath = clone });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("Include every specialist", await result.Content.ReadAsStringAsync());
        (await owner.PostAsJsonAsync("/api/projects", new { name = "Retry", root })).EnsureSuccessStatusCode();
    }
}
