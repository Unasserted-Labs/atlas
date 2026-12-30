using System.Net;
using System.Net.Http.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    [Fact]
    public async Task A_stale_link_in_a_normal_clone_cannot_be_used_by_an_agent()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "source");
        var path = "/api/projects/" + setup.Project.Id;
        var repo = setup.Project.Root;
        Assert.Equal("false", ExpertiseGit(repo, "rev-parse", "--is-bare-repository"));

        var head = "empty";
        async Task Save(string key, KnowledgeChange change) =>
            head = (await KnowledgeCall(owner, path + "/save", new SaveRequest(head, key, Changes: [change])))
                .GetProperty("head").GetString()!;
        await Save("first", new("Inventory", "failure", "Loses stock"));
        var id = (await KnowledgeCall(owner, path + "/read", new { })).GetProperty("records")[0].GetProperty("id").GetString();
        await Save("link", new("Shipping", "link", "", LinkId: id));
        await Save("fix", new("Inventory", "correction", "Conserved", Supersedes: id));

        var clone = Path.Join(directory, "donor");
        CommitAtlas(repo);
        ExpertiseGit(directory, "clone", "--no-local", repo, clone);
        var connection = await KnowledgeCall(owner, "/api/projects", new { name = "Copy", root = clone });
        var route = "/api/projects/" + connection.GetProperty("project").GetProperty("id").GetString();
        var file = Directory.GetFiles(Path.Join(clone, ".atlas", "records"), "*.md")
            .Single(f => File.ReadAllText(f).Contains("Conserved"));
        var record = Atlas.Portable.Store.Parse(File.ReadAllText(file), Path.GetFileNameWithoutExtension(file));
        Assert.Equal(2, record.Specialists!.Length);
        File.WriteAllText(file, Atlas.Portable.Store.Render(record with { Specialists = [record.Specialists[0]] }));
        ExpertiseGit(clone, "-c", "user.name=Fixture", "-c", "user.email=test@example.org", "commit", "-am", "Incomplete link");

        var result = await owner.PostAsJsonAsync(route + "/consult", new { task = "stock" });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains("Include every specialist", await result.Content.ReadAsStringAsync());
        Assert.Empty(ExpertiseGit(clone, "status", "--porcelain"));
        File.WriteAllText(file, Atlas.Portable.Store.Render(record));
        Assert.Contains("Conserved", (await KnowledgeCall(owner, route + "/consult", new { task = "stock" })).GetRawText());
    }
}
