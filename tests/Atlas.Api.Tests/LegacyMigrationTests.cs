using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    private static async Task<JsonElement> JournalAction(HttpClient owner, ProjectSetup setup, string path, object payload)
    {
        var response = await owner.PostAsJsonAsync($"/api/projects/{setup.Project.Id}/{path}", payload);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Curated_groups_import_as_references_preserving_exclusions_and_links_with_no_raw_conversation()
    {
        ProjectSetup setup;
        string head;
        string original;
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            setup = await Bind(owner, "legacy");
            using var agent = Adapter(setup);
            await Capture(agent, setup, "a", "Solid matter. Sensitive user wording.", answer: "Personal note.");
            original = (await Timeline(owner, setup)).Single().Id;
            await Capture(agent, setup, "b", "Solid matter. Revised.");
            var revision = (await Timeline(owner, setup)).Single(t => t.SessionId == "b").Id;
            await Capture(agent, setup, "c", "Solid matter. Excluded.");
            var excluded = (await Timeline(owner, setup)).Single(t => t.SessionId == "c").Id;
            var tree = await Tree(owner, setup);
            var inferred = tree.Specialists.Single(t => t.Name == "Solid matter");
            var edit = new EditSpecialist(inferred.Id, "Physics", ["Rigids"], false, [original, revision], inferred.Version);
            (await owner.PostAsJsonAsync(Groups(setup), edit)).EnsureSuccessStatusCode();
            var hidden = new EditSpecialist(null, "Confidential", [], true, [excluded]);
            (await owner.PostAsJsonAsync(Groups(setup), hidden)).EnsureSuccessStatusCode();
            var preview = await JournalAction(owner, setup, "import", new { expectedHead = "empty", dryRun = true });
            Assert.Equal(1, preview.GetProperty("count").GetInt32());
            Assert.Equal("empty", preview.GetProperty("head").GetString());
            Assert.DoesNotContain("Sensitive user wording", preview.GetRawText());
            Assert.DoesNotContain("Confidential", preview.GetRawText());

            (await owner.PostAsJsonAsync(Relation(setup, revision), new TurnRelation(original))).EnsureSuccessStatusCode();
            var stale = await owner.PostAsJsonAsync($"/api/projects/{setup.Project.Id}/import",
                new { expectedHead = "empty", dryRun = false, fingerprint = preview.GetProperty("fingerprint") });
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

            preview = await JournalAction(owner, setup, "import", new { expectedHead = "empty", dryRun = true });
            var result = await JournalAction(owner, setup, "import",
                new { expectedHead = "empty", dryRun = false, fingerprint = preview.GetProperty("fingerprint") });
            head = result.GetProperty("head").GetString()!;
            Assert.NotEqual("empty", head);
            var export = await owner.GetStringAsync($"/api/projects/{setup.Project.Id}/export?pin={head}");
            Assert.Contains("## Physics", export);
            Assert.Contains("Rigids", export);
            Assert.Contains($"journal:{setup.Project.Id}:{original}", export);
            Assert.Contains($"{revision}:supersedes:{original}", export);
            Assert.DoesNotContain(excluded, export);
            Assert.DoesNotContain("Confidential", export);
            Assert.DoesNotContain("Sensitive user wording", export);
            Assert.DoesNotContain("Personal note", export);
            Assert.Equal(3, (await Timeline(owner, setup)).Length);
            Assert.Equal(3, (await Tree(owner, setup)).Specialists.SelectMany(x => x.TurnIds).Distinct().Count());
        }

        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            var again = await JournalAction(owner, setup, "import", new { expectedHead = head, dryRun = false });
            Assert.Equal(0, again.GetProperty("count").GetInt32());
            Assert.Equal(head, again.GetProperty("head").GetString());
            await JournalAction(owner, setup, "clear-journal", new { });
            Assert.Empty(await Timeline(owner, setup));
            Assert.Empty((await Tree(owner, setup)).Specialists);
            var export = await owner.GetStringAsync($"/api/projects/{setup.Project.Id}/export?pin={head}");
            Assert.Contains($"journal:{setup.Project.Id}:{original} (unavailable)", export);
            Assert.Contains("Rigids", export);
        }
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
        {
            Assert.Empty(await Timeline(owner, setup));
            Assert.Empty((await Tree(owner, setup)).Specialists);
        }
    }

    [Fact]
    public async Task Legacy_files_remain_byte_identical_when_importing_more_sources_than_fit_one_record()
    {
        ProjectSetup setup;
        using (var host = new AtlasFactory(Data))
        using (var owner = host.CreateClient())
            setup = await Bind(owner, "archive");

        // Old journal format on disk, including one stale link. Do not go through the
        // current capture pipeline, which could mask incompatibilities with old files.
        var folder = Path.Combine(Data, "projects", setup.Project.Id);
        var links = Path.Combine(folder, "organization", "links.json");
        Directory.CreateDirectory(Path.GetDirectoryName(links)!);
        var ids = Enumerable.Range(0, 130).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        var input = new Dictionary<string, string>();
        foreach (var id in ids)
        {
            var entry = new ProjectTurn(id, "same", id, DateTime.UnixEpoch, "Original prompt.", "Original answer.",
                "completed", null, null, null, null);
            input[Path.Combine(folder, id + ".json")] = JsonSerializer.Serialize(new { Turn = entry, Stopped = true });
        }
        var missing = Guid.NewGuid().ToString("N");
        var group = new
        {
            Name = "Archive", Kind = "custom", Aliases = new[] { "Old" }, Hidden = false,
            Include = ids.Append(missing).ToArray(), Exclude = Array.Empty<string>()
        };
        input[links] = JsonSerializer.Serialize(new
        {
            Groups = new Dictionary<string, object> { [Guid.NewGuid().ToString("N")] = group }, Links = new { }
        });
        foreach (var (path, content) in input) File.WriteAllText(path, content);
        using var restored = new AtlasFactory(Data);
        using var ownerClient = restored.CreateClient();
        var report = await JournalAction(ownerClient, setup, "import", new { expectedHead = "empty", dryRun = false });
        Assert.Equal(1, report.GetProperty("count").GetInt32());
        Assert.Equal(1, report.GetProperty("unavailable").GetInt32());
        var export = await ownerClient.GetStringAsync($"/api/projects/{setup.Project.Id}/export");
        Assert.DoesNotContain(missing, export);
        Assert.DoesNotContain("Original prompt.", export);
        Assert.All(ids, id => Assert.Contains($"journal:{setup.Project.Id}:{id}", export));
        foreach (var (path, content) in input) Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public async Task Clearing_private_text_is_idempotent_and_preserves_other_checkouts()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var first = await Bind(owner, "one");
        var second = await Bind(owner, "two");
        using var client = Adapter(first);
        using var other = Adapter(second);
        await Capture(client, first, "first", "Solid matter.");
        await Capture(other, second, "other", "Solid matter.");
        var response = await Send(client, new("UserPromptSubmit", first.Project.Root, "later", "1", "Solid matter."));
        Assert.NotNull(response.Receipt);
        await JournalAction(owner, first, "clear-journal", new { });
        await JournalAction(owner, first, "clear-journal", new { });
        Assert.Empty(await Timeline(owner, first));
        Assert.Single(await Timeline(owner, second));
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Recall, new { response.Receipt })).StatusCode);
    }

    [Fact]
    public async Task Import_never_overwrites_an_existing_specialist_or_exports_a_later_decision_at_an_earlier_pin()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var setup = await Bind(owner, "decisions");
        using var client = Adapter(setup);
        await Capture(client, setup, "first", "Solid matter.");
        var turn = Assert.Single(await Timeline(owner, setup));
        var edit = new EditSpecialist(null, "physics", ["NewAlias"], false, [turn.Id]);
        (await owner.PostAsJsonAsync(Groups(setup), edit)).EnsureSuccessStatusCode();
        var baseline = await JournalAction(owner, setup, "checkpoint", new CheckpointRequest("empty", "baseline",
            Changes: [new("Physics", "document", "An imported document.\n\n<img src=x>")]));
        var head = baseline.GetProperty("head").GetString();
        var report = await JournalAction(owner, setup, "import", new { expectedHead = head, dryRun = false });
        Assert.Equal(head, report.GetProperty("head").GetString());
        Assert.Equal(0, report.GetProperty("count").GetInt32());
        Assert.Equal("physics", report.GetProperty("conflicts")[0].GetString());
        await JournalAction(owner, setup, "checkpoint",
            new CheckpointRequest(head!, "future", Changes: [new("Physics", "decision", "Later decision.")]));
        var old = await owner.GetStringAsync($"/api/projects/{setup.Project.Id}/export?pin={head}");
        Assert.DoesNotContain("Later decision.", old);
        Assert.DoesNotContain("NewAlias", old);
        Assert.Contains("    <img src=x>", old);
    }
}
