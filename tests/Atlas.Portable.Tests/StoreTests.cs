namespace Atlas.Portable.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string project = Directory.CreateTempSubdirectory().FullName;
    private string DirectoryPath => Path.Join(project, ".atlas");
    private string Records => Path.Join(DirectoryPath, "records");
    private static readonly Lesson Example = new("room.capacity", "procedure", "Bookings", "Check the layout",
        "Look up the seating plan.\n\n---\n\nCheck capacity.", "Facilities handbook", "policy",
        Key: "layout", Choice: "theatre", Path: "handbook:rooms#2", Revision: "Spring 2026", EventId: "survey-1");

    public void Dispose() => Directory.Delete(project, true);

    [Fact]
    public void Initialization_preserves_custom_guidance_and_handles_an_absent_records_directory()
    {
        var store = new Store(project);
        store.Init();
        var readme = Path.Join(DirectoryPath, "README.md");
        var sample = File.ReadAllText(readme).Split("```markdown\n")[1].Split("```")[0];
        Assert.Equal("policy", Store.Parse(sample, "room-capacity").Origin);
        File.WriteAllText(readme, "Our conventions.");
        store.Init();
        Assert.Equal("Our conventions.", File.ReadAllText(readme));
        Directory.Delete(Records);
        Assert.Empty(store.ReadAll());
        store.Save(Example);
        store.Init();
        Assert.Equal(Example, Assert.Single(store.ReadAll()));
        Assert.Equal([".atlas", ".git"], Directory.EnumerateFileSystemEntries(project)
            .Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Record_round_trips_and_versions_ignore_line_endings_and_json_layout()
    {
        var original = Example with { Title = "Résumé & <layout>" };
        var text = Store.Render(original);
        Assert.Contains(original.Body, text);
        Assert.DoesNotContain("\"status\"", text);
        var edited = text.Replace("\n", "\r\n").Replace("  \"id\": ", "\"id\":");
        var parsed = Store.Parse(edited, original.Id);
        Assert.Equal(original, parsed);
        Assert.Equal(Store.Version(original), Store.Version(parsed));
    }

    [Fact]
    public void Record_versions_remain_stable_for_the_same_canonical_content()
    {
        var lesson = new Lesson("test.run", "procedure", "Testing", "Run tests",
            "Run the suite.\n\n---\n\nVerify the output.", "ParserTests passed", "test",
            Key: "suite", Choice: "parser", Path: "tests/Parser.cs", Revision: new string('a', 40), EventId: "run-1");
        var parsed = Store.Parse(Store.Render(lesson), lesson.Id);
        Assert.Equal("02c2900ff8d3be3617c65594702b12e5c32526ee9109c9759cb0c41a742d07f8", Store.Version(parsed));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Section 4: Seating?", null)]
    [InlineData(null, "edition-3")]
    [InlineData("urn:catalogue:rooms", "2026-04-10")]
    public void Source_labels_are_optional_and_preserved_verbatim(string? path, string? revision)
    {
        var store = new Store(project);
        store.Init();
        var lesson = Example with { Path = path, Revision = revision, Origin = "booking-office" };
        store.Save(lesson);
        Assert.Equal(lesson, Assert.Single(store.ReadAll()));
    }

    [Fact]
    public void Writes_distinguish_creation_from_replacement_and_protect_manual_edits()
    {
        var store = new Store(project);
        store.Init();
        Assert.Throws<InvalidDataException>(() => store.Save(Example, "gone"));
        store.Save(Example);
        Assert.Throws<InvalidDataException>(() => store.Save(Example));
        var amended = Example with { Evidence = "Facilities handbook 2026" };
        store.Save(amended, Store.Version(Example));
        Assert.Equal(amended, Assert.Single(store.ReadAll()));
        var path = Assert.Single(Directory.GetFiles(Records));
        File.AppendAllText(path, "More evidence.\n");
        Assert.Throws<InvalidDataException>(() => store.Save(Example, Store.Version(amended)));
        Assert.Contains("More evidence.", Assert.Single(store.ReadAll()).Body);
        Assert.Single(Directory.GetFiles(Records));
    }

    [Fact]
    public async Task Editors_working_from_the_same_version_cannot_both_publish()
    {
        var store = new Store(project);
        store.Init();
        store.Save(Example);
        var version = Store.Version(Example);
        var writes = Enumerable.Range(1, 8).Select(i => Task.Run(() =>
        {
            var edit = Example with { Title = $"Edit {i}" };
            try
            {
                new Store(project).Save(edit, version);
                return edit;
            }
            catch (Exception e) when (e is IOException or InvalidDataException) { return null; }
        }));
        var results = await Task.WhenAll(writes);
        var published = Assert.Single(results, result => result != null);
        Assert.Equal(published, Assert.Single(store.ReadAll()));
        Assert.Single(Directory.GetFiles(Records));
    }

    [Fact]
    public void Strict_headers_and_manifest_reject_ambiguous_or_unknown_content()
    {
        var text = Store.Render(Example);
        Assert.Throws<InvalidDataException>(() => Store.Parse(text, "other"));
        foreach (var replacement in new[] { "2", "1, \"schema\": 1", "1, \"logs\": []", "1, \"status\": \"accepted\"", "1, \"password\": \"x\"" })
            Assert.Throws<InvalidDataException>(() => Store.Parse(text.Replace("\"schema\": 1", "\"schema\": " + replacement), Example.Id));
        var store = new Store(project);
        store.Init();
        var file = Path.Join(DirectoryPath, "atlas.json");
        File.WriteAllText(file, """{"schema":2}""");
        Assert.Throws<InvalidDataException>(store.Init);
        Assert.Throws<InvalidDataException>(() => store.ReadAll());
        Assert.Throws<InvalidDataException>(() => store.Save(Example));
        Assert.Equal("""{"schema":2}""", File.ReadAllText(file));
    }

    [Fact]
    public void Invalid_values_never_reach_disk()
    {
        var store = new Store(project);
        store.Init();
        foreach (var lesson in new[] {
            Example with { Id = "../escape" }, Example with { Kind = "log" }, Example with { Id = "con" },
            Example with { Origin = "bad origin" }, Example with { Title = "two\nlines" }, Example with { Key = null },
            Example with { EventId = "Bad!" }, Example with { Body = new string('x', 32001) },
            Example with { Evidence = "password=hidden" }, Example with { Path = "case\nnotes" },
            Example with { Path = @"C:\tmp" }, Example with { Path = new string('p', 513) },
            Example with { Body = "My machine at /home/me" }, Example with { Revision = "password=hidden" },
            Example with { Revision = " " }, Example with { Revision = new string('r', 257) }
        })
            Assert.Throws<InvalidDataException>(() => store.Save(lesson));
        Assert.Empty(Directory.GetFiles(Records));
    }

    [Fact]
    public void Links_cannot_redirect_initialization_or_record_access()
    {
        if (OperatingSystem.IsWindows()) return; // Creating symlinks may require elevation.
        var store = new Store(project);
        var outside = Directory.CreateDirectory(Path.Join(project, "elsewhere")).FullName;
        Directory.CreateSymbolicLink(DirectoryPath, outside);
        Assert.Throws<InvalidDataException>(store.Init);
        Assert.False(Directory.Exists(Path.Join(project, ".git")));
        Directory.Delete(DirectoryPath);
        store.Init();
        Directory.Delete(Records);
        Directory.CreateSymbolicLink(Records, outside);
        Assert.Throws<InvalidDataException>(() => store.Save(Example));
        Assert.Empty(Directory.GetFileSystemEntries(outside));
        Directory.Delete(Records);
        Directory.CreateDirectory(Records);
        var target = Path.Join(outside, "missing");
        File.CreateSymbolicLink(Path.Join(Records, Example.Id + ".md"), target);
        Assert.Throws<InvalidDataException>(() => store.ReadAll());
        Assert.Throws<InvalidDataException>(() => store.Save(Example));
        Assert.False(File.Exists(target));
    }
}
