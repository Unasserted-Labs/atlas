using System.Text.Json;
using System.Net.Http.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed class MigrationTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("atlas-migrate-").FullName;
    private const string Project = "542983836b5e49ada39eee5b249781cb";
    private const string Planning = "a9155fcf0eb44afb88619e72e434b131";
    private const string Booking = "d9f299b20cfb40c4aa9671ea7947c41a";
    private const string Choice = "378241cb416a41c3b229f2846b118f89";
    private const string Correction = "f2d324a72ca1496ebec79c66167428f0";
    private const string Revision = "b588cca2b86e4cc67385f245ad4d52598fee5a9a";
    private const string Created = "2026-01-15T09:15:42.1234567Z";
    private string Projects => Path.Join(directory, "data", "expertise", "projects");
    private string Source => Path.Join(Projects, Project, "expertise.git");
    private string Target => Path.Join(directory, "new private folder");

    public void Dispose() => AtlasFactory.RemoveFixture(directory);

    // Reproduce the JSON emitted by the v0.5 binary without depending on its retired writer.
    private (string First, string Main, string Fork) Fixture(string? damage = null, bool shallow = false)
    {
        var work = Directory.CreateDirectory(Path.Join(directory, "work")).FullName;
        var git = new GitHistory(work);
        git.GitRead("init", "--quiet", "--template=", "-b", "main");
        void Write(string path, object value)
        {
            var full = Path.Join(work, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, JsonSerializer.Serialize(value));
        }
        string Commit(string summary)
        {
            Write("checkpoint.json", new
            {
                format = summary == "Bad format" ? 3 : 2, created = Created, author = "owner", summary,
                git = new { branch = "trunk", revision = Revision, dirty = true }
            });
            git.GitRead("add", "-A");
            git.GitRead("-c", "user.name=Fixture", "-c", "user.email=test@localhost", "commit", "-m", summary);
            return git.Resolve("HEAD");
        }
        void Record(string id, string text, string? previous = null) => Write($"lessons/{id}.json", new
        {
            id, specialist = "Planning", kind = previous == null ? "decision" : "correction", text,
            basis = "Checklist\nInspect both.", limitations = "In public parks only",
            sources = Enumerable.Range(1, 128).Select(i => $"cases/{i}.json"), supersedes = previous,
            created = Created, active = true, author = "owner", revision = Revision,
            appliesWhen = "Before planning", check = "Review again", dirty = true, decision = "standard",
            outcome = previous == null ? "high" : "weather", when = new { occasion = new[] { "Festival", "Picnic" } },
            origin = "Council ordinance"
        });
        void Topic(string id, string name, params string[] records) => Write($"specialists/{id}.json", new
        {
            id, name, description = "Review procedure", aliases = new[] { "Plan" }, paths = new[] { "guide.md" },
            parentId = id == Planning ? null : Planning, records
        });

        Record(Choice, new string('é', 32000));
        Topic(Planning, "Planning", Choice);
        Topic(Booking, "Booking", Choice);
        var first = Commit("Choose a standard");
        if (damage != null)
        {
            if (damage == "Credential") Record(Choice, "token=private-example");
            if (damage == "Unknown field") Write($"lessons/{Choice}.json", new { id = Choice, unsupported = true });
            if (damage == "Missing link") Topic(Booking, "Booking", Correction);
            Commit(damage);
            Record(Choice, new string('é', 32000));
        }
        Record(Correction, "Monitor the weather first.", Choice);
        Topic(Planning, "Planning", Choice, Correction);
        Topic(Booking, "Bookings", Choice, Correction);
        var main = Commit("Refine policy");
        string fork = first;
        if (!shallow)
        {
            git.GitRead("checkout", "-b", "alternate", first);
            Topic(Booking, "Events", Choice);
            fork = Commit("Rename specialist");
            git.GitRead("checkout", "main");
        }
        git.GitRead("config", "core.bare", "true");
        Directory.CreateDirectory(Path.GetDirectoryName(Source)!);
        Directory.Move(Path.Join(work, ".git"), Source);
        if (shallow) File.WriteAllText(Path.Join(Source, "shallow"), main + "\n");
        else
        {
            File.WriteAllText(Path.Join(Projects, "bindings.json"), JsonSerializer.Serialize(new[] { new
            {
                Project = new { Id = Project, Name = "Venue", Root = "original", Branch = "main", Pin = first, Writable = true, AutoContinue = true },
                Digest = "credential digest", CodexBlock = "managed settings",
                Stores = new[] { new { Alias = "rules", Pin = first, StoreId = Booking } }
            } }));
            File.WriteAllText(Path.Join(Projects, Project, "receipt"), "private retry");
        }
        return (first, main, fork);
    }

    [Fact]
    public async Task Discovery_exposes_only_the_path_and_display_fields_of_a_legacy_source()
    {
        Fixture();
        using var host = new AtlasFactory(Path.Join(directory, "data"));
        using var owner = host.CreateClient();
        var response = await owner.GetFromJsonAsync<JsonElement>("/api/migrations");
        var entry = Assert.Single(response.GetProperty("projects").EnumerateArray());
        Assert.Equal(3, entry.EnumerateObject().Count());
        Assert.Equal(Source, entry.GetProperty("source").GetString());
        Assert.Equal("Venue", entry.GetProperty("name").GetString());
        Assert.Equal("original", entry.GetProperty("root").GetString());
        Assert.False(File.Exists(Path.Join(directory, "data", "expertise", "folders.json")));
    }

    [Fact]
    public void Preview_then_publish_maps_every_pin_and_leaves_all_private_state_in_place()
    {
        var (first, main, fork) = Fixture();
        string[] Fingerprints() => Directory.EnumerateFiles(Projects, "*", SearchOption.AllDirectories)
            .Order().Select(f => f + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).ToArray();
        var before = Fingerprints();
        var preview = MigrationCommand.Execute(Source, Target);
        Assert.False(Path.Exists(Target));
        Assert.Equal(before, Fingerprints());
        Assert.Null(preview.Pins);
        Assert.Equal(3, preview.Checkpoints);
        Assert.Equal(1, preview.Branches["main"].Corrections);
        Assert.Equal(2, preview.Branches["main"].Shared);
        var binding = Assert.Single(preview.Bindings);
        Assert.Equal(first, binding.Pin);
        Assert.Equal("rules", Assert.Single(binding.Attachments).Alias);

        Assert.Equal(0, MigrationCommand.Run(["migrate", "--from", Source, "--to", Target, "--apply"]));
        Assert.Equal(before, Fingerprints());
        var map = File.ReadAllText(Path.Join(Target, ".git", MigrationCommand.MapFile));
        Assert.DoesNotContain("credential digest", map);
        Assert.DoesNotContain("managed settings", map);
        var report = JsonSerializer.Deserialize<MigrationCommand.Report>(map, JsonSerializerOptions.Web)!;
        Assert.Equal("Planning", report.OriginalSpecialists![Choice]);
        var pins = report.Pins!;
        var git = new GitHistory(Target);
        Assert.Equal(pins[main], git.Resolve("HEAD"));
        Assert.Equal(pins[fork], git.Resolve("alternate"));
        Assert.Empty(git.GitRead("for-each-ref", "refs/atlas/"));
        Assert.Equal(pins[first], git.Resolve("main^"));
        Assert.Equal(pins[first], git.Resolve("alternate^"));
        Assert.Equal("3", git.GitRead("rev-list", "--count", "--all").Trim());
        Assert.Empty(git.GitRead("status", "--porcelain"));
        Assert.Empty(git.GitRead("remote"));
        Assert.All(git.GitRead("ls-files").Split('\n', StringSplitOptions.RemoveEmptyEntries), s => Assert.StartsWith(".atlas/", s));
        Assert.DoesNotContain("private retry", string.Join("", Directory.GetFiles(Path.Join(Target, ".atlas"), "*",
            SearchOption.AllDirectories).Select(File.ReadAllText)));

        var original = Assert.Single(git.ReadAt(pins[first]));
        Assert.Null(original.Supersedes);
        Assert.Equal(new string('é', 32000), original.Body);
        Assert.Equal(128, original.Sources!.Length);
        Assert.Equal("cases/128.json", original.Sources[^1]);
        Assert.Equal("Checklist\nInspect both.", original.Evidence);
        Assert.Equal("Council ordinance", original.SourceOrigin);
        Assert.Equal("Before planning", original.AppliesWhen);
        Assert.Equal("Review again", original.Check);
        Assert.Equal("In public parks only", original.Limitations);
        Assert.Equal("standard", original.Key);
        Assert.Equal("high", original.Choice);
        Assert.Equal("ATLAS", original.Scope);
        Assert.Equal(new[] { "Festival", "Picnic" }, original.When!["occasion"]);
        Assert.Equal(Revision, original.Revision);
        Assert.True(original.Dirty);
        Assert.Equal("owner", original.Author);
        var current = new Store(Target);
        var records = current.ReadAll();
        Assert.Equal(Store.Version(original), Store.Version(records.Single(r => r.Id == Choice)));
        var fix = records.Single(r => r.Id == Correction);
        Assert.Equal(Choice, fix.Supersedes);
        var context = new Query(Target).Context("standard", 4096, facts: new Dictionary<string, string> { ["occasion"] = "Picnic" });
        Assert.Contains(fix.Body, context);
        Assert.DoesNotContain(Choice, context);
        Assert.Equal(new[] { Planning, Booking }, fix.Specialists);
        var specialist = current.ReadSpecialists().Single(t => t.Id == Booking);
        Assert.Equal("Bookings", specialist.Name);
        Assert.Equal(Planning, specialist.ParentId);
        Assert.Equal("Events", git.ReadCatalogAt(pins[fork]).Specialists.Single(t => t.Id == Booking).Name);
        Assert.Throws<AtlasProblem>(() => MigrationCommand.Execute(Source, Target, true));
        Assert.Equal(before, Fingerprints());
    }

    [Theory]
    [InlineData("Bad format")]
    [InlineData("Credential")]
    [InlineData("Unknown field")]
    [InlineData("Missing link")]
    public void A_damaged_historical_tree_blocks_even_when_the_tip_is_valid(string damage)
    {
        Fixture(damage);
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Target));
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Target, true));
        Assert.False(Path.Exists(Target));
        Assert.Empty(Directory.EnumerateDirectories(directory, ".atlas-migrate-*"));
    }

    [Fact]
    public void A_shallow_attachment_requires_an_explicit_exact_pin_and_becomes_a_single_root()
    {
        var (first, main, _) = Fixture(shallow: true);
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Target, true));
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Target, true, first));
        Assert.False(Path.Exists(Target));
        var report = MigrationCommand.Execute(Source, Target, true, main);
        Assert.True(report.SnapshotOnly);
        Assert.Equal(main, Assert.Single(report.Pins!).Key);
        Assert.Empty(new GitHistory(Target).GitRead("show", "-s", "--format=%P", "HEAD").Trim());
    }

    [Fact]
    public void Destination_cannot_reuse_a_directory_or_publish_inside_another_checkout()
    {
        Fixture();
        Directory.CreateDirectory(Target);
        Assert.Throws<AtlasProblem>(() => MigrationCommand.Execute(Source, Target, true));
        var host = new GitHistory(Target);
        host.GitRead("init", "--quiet", "--template=", ".");
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Path.Join(Target, "nested"), true));
        Assert.Throws<InvalidDataException>(() => MigrationCommand.Execute(Source, Path.Join(Source, "nested"), true));
        Assert.Throws<AtlasProblem>(() => MigrationCommand.Execute(Source, Path.Join(Projects, "nested"), true));
        Assert.Empty(host.GitRead("status", "--porcelain"));
    }
}
