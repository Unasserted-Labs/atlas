using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;
using Microsoft.Extensions.DependencyInjection;

namespace Atlas.Api.Tests;

public sealed partial class ProjectWorktreeTests
{
    private (string Clone, string First, string Second) Specialist()
    {
        var repo = new KnowledgeRepository(Path.Join(temp, "expertise donor"), "donor");
        string Save(string head, string label) => repo.Commit("main", "owner", new(null, null, null),
            new(head, label, Changes: [new("Framework", "decision", label)])).Head;
        var first = Save("empty", "First");
        var second = Save(first, "Second");
        repo.Fork("sibling", first);
        return (repo.RepositoryPath, first, second);
    }

    [Fact]
    public async Task Attachment_swap_is_conditional_and_staged_outside_writable_history()
    {
        var invalid = Commit(); // Source Git tree, not an ATLAS checkpoint.
        var (clone, first, second) = Specialist();
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var projects = host.Services.GetRequiredService<ProjectRegistry>();
        var setup = await Post<ProjectSetup>(owner, "/api/projects", new { name = "Workspace", root = Source, writable = true });
        using var agent = Agent(setup);
        var id = setup.Project.Id;
        var project = "/api/projects/" + id;
        var api = project + "/attachments";
        var local = (await Post<CheckpointResult>(owner, project + "/checkpoint", new CheckpointRequest("empty", "local",
            Changes: [new("Workspace", "decision", "Local only")]))).Head;
        var open = await Post<JsonElement>(owner, project + "/open", new { });
        var path = open.GetProperty("repositoryPath").GetString()!;
        var request = new AttachRequest("frame", clone, first);
        Assert.False((await agent.PostAsJsonAsync("/agent/v1/project/attachments", request)).IsSuccessStatusCode);
        foreach (var alias in new[] { "local", "Local", "FRAME", "a/b", ".git", " x", "--from", "x:y" })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(api, request with { Alias = alias })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(api, request with { Pin = "main" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(api, request with { ClonePath = "relative" })).StatusCode);
        Assert.Empty(projects.ListAttachments(id));
        Assert.Equal(new AttachmentInfo("frame", first), Assert.Single(await Post<AttachmentInfo[]>(owner, api, request)));
        Assert.Throws<AtlasProblem>(() => projects.Attachments(setup.Project));
        var grant = Assert.Single(projects.List());
        Assert.True(grant.Writable);
        Assert.Equal(setup.Project.GrantVersion + 1, grant.GrantVersion);
        var attached = Assert.Single(projects.Attachments(grant)).Repository.RepositoryPath;
        Assert.NotEqual(clone, attached);
        Assert.NotEqual(path, attached);
        Assert.Equal(first, Git(attached, "rev-parse", "main"));
        var swap = request with { Pin = second, ExpectedPin = first };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(api, request with { Pin = second })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(api,
            swap with { ClonePath = Source, Pin = invalid })).StatusCode);
        Assert.Equal(first, Assert.Single(projects.Attachments(grant)).Pin);
        Assert.Empty(Directory.EnumerateDirectories(Path.Join(host.Root, "expertise", "connections"), "pending-*"));
        var results = await Task.WhenAll(owner.PostAsJsonAsync(api, swap), owner.PostAsJsonAsync(api, swap));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.False(Directory.Exists(attached));
        var replaced = Assert.Single(projects.Attachments(Assert.Single(projects.List())));
        Assert.Equal(second, replaced.Pin);
        Assert.Equal("1", Git(replaced.Repository.RepositoryPath, "rev-list", "--count", "main"));
        Assert.Single(replaced.Repository.Branches());
        Assert.Equal(local, Git(path, "for-each-ref", "--format=%(objectname)", "refs/atlas"));
        Assert.Equal("1", Git(path, "rev-list", "--count", local));
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(api + "/remove",
            new DetachRequest("frame", first))).StatusCode);
        Assert.Equal(second, Assert.Single((await owner.GetFromJsonAsync<AttachmentInfo[]>(api))!).Pin);
        Assert.Empty(await Post<AttachmentInfo[]>(owner, api + "/remove", new DetachRequest("frame", second)));
        Assert.False(Directory.Exists(replaced.Repository.RepositoryPath));
        Assert.Equal(second, Git(clone, "rev-parse", "main"));
        Assert.Equal(local, (await Post<JsonElement>(agent, "/agent/v1/project/context", new { })).GetProperty("head").GetString());
    }

    [Fact]
    public async Task Attachments_are_owned_by_one_binding_even_when_local_history_is_shared()
    {
        Commit();
        var (clone, first, second) = Specialist();
        var data = Path.Join(temp, "storage");
        string main, linked;
        using (var host = new AtlasFactory(data))
        using (var owner = host.CreateClient())
        {
            main = (await Post<ProjectSetup>(owner, "/api/projects", new { name = "Workspace", root = Source })).Project.Id;
            var path = "/api/projects/" + main;
            var local = await Post<CheckpointResult>(owner, path + "/checkpoint", new CheckpointRequest("empty", "save",
                Changes: [new("Workspace", "decision", "Test")]));
            await Post<AttachmentInfo[]>(owner, path + "/attachments", new AttachRequest("a", clone, first));
            linked = (await Post<ProjectSetup>(owner, path + "/worktree",
                new { branch = "main", pin = local.Head, root = Target, existing = false })).Project.Id;
            var api = "/api/projects/" + linked + "/attachments";
            Assert.Empty((await owner.GetFromJsonAsync<AttachmentInfo[]>(api))!);
            await Post<AttachmentInfo[]>(owner, api, new AttachRequest("a", clone, second));
            await Post<AttachmentInfo[]>(owner, api, new AttachRequest("b", clone, first));
        }
        AtlasFactory.RemoveFixture(clone);
        using var next = new AtlasFactory(data);
        using var client = next.CreateClient();
        var registry = next.Services.GetRequiredService<ProjectRegistry>();
        MountedStore[] Read(string id) => registry.Attachments(registry.List().Single(p => p.Id == id));
        var one = Assert.Single(Read(main));
        Assert.Equal(first, one.Pin);
        var child = Read(linked);
        Assert.Equal(new[] { second, first }, child.Select(s => s.Pin));
        Assert.Equal(second, child[0].Repository.Head("main"));
        Assert.NotEqual(child[1].Repository.RepositoryPath, one.Repository.RepositoryPath);
        (await client.PostAsJsonAsync("/api/projects/" + linked + "/delete", new { })).EnsureSuccessStatusCode();
        Assert.All(child, mount => Assert.False(Directory.Exists(mount.Repository.RepositoryPath)));
        Assert.True(Directory.Exists(one.Repository.RepositoryPath));
        Assert.Equal(first, Assert.Single(Read(main)).Pin);
    }

    [Fact]
    public async Task Attachment_cli_targets_the_current_binding_and_never_rotates_its_token()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var (clone, first, second) = Specialist();
        Directory.CreateDirectory(Source);
        var data = Path.Join(temp, "app data");
        async Task<JsonElement> Cli(params string[] args)
        {
            var start = new ProcessStartInfo("dotnet") {
                WorkingDirectory = Source, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
            };
            foreach (var arg in new[] { typeof(Program).Assembly.Location }.Concat(args).Concat(["--data-dir", data]))
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(0, process.ExitCode);
            Assert.DoesNotContain(ProjectRegistry.Prefix, await stderr);
            if (args[0] != "init") Assert.DoesNotContain(ProjectRegistry.Prefix, await stdout);
            return JsonSerializer.Deserialize<JsonElement>(await stdout);
        }

        var config = await Cli("init");
        var token = config.GetProperty("env").GetProperty("ATLAS_PROJECT_TOKEN").GetString();
        var repo = await Cli("store");
        Assert.Equal("empty", repo.GetProperty("head").GetString());
        Assert.True(Directory.Exists(repo.GetProperty("repositoryPath").GetString()));
        await Cli("attach", "frame", "--from", clone, "--pin", first);
        Assert.Equal(first, (await Cli("attachments"))[0].GetProperty("pin").GetString());
        var swap = await Cli("attach", "frame", "--from", clone, "--pin", second, "--expected-pin", first);
        Assert.Equal(second, swap[0].GetProperty("pin").GetString());
        Assert.Empty((await Cli("detach", "frame", "--expected-pin", second)).EnumerateArray());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Source));
        using var host = new AtlasFactory(data);
        using var client = host.CreateClient();
        var registry = host.Services.GetRequiredService<ProjectRegistry>();
        var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        ctx.Request.Headers.Authorization = "Bearer " + token;
        Assert.Equal(4, registry.Authenticate(ctx).GrantVersion);
    }
}
