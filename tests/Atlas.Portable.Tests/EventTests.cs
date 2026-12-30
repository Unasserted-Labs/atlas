using Atlas.Tests;

namespace Atlas.Portable.Tests;

public sealed class EventTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-events-").FullName;
    private string Queue => Path.Join(root, ".atlas", ".pending");
    private Events Events => new(root);

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void Reminders_require_initialization_are_local_and_deduplicate_by_id()
    {
        Assert.Throws<InvalidDataException>(() => Events.Observe("review", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        new Store(root).Init();
        Assert.Empty(Events.Pending());
        Assert.False(Directory.Exists(Queue));
        var review = Events.Observe("review", "b");
        var conversation = Events.Observe("conversation", "a");
        Assert.Equal(review, Events.Observe("review", "b"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "b"));
        Assert.Equal([conversation, review], Events.Pending());
        Events.Acknowledge("b");
        Events.Acknowledge("b");
        Assert.Equal(conversation, Assert.Single(Events.Pending()));
        Assert.Empty(new Store(root).ReadAll());
    }

    [Fact]
    public void Counts_are_optional_for_any_event_kind_and_never_partially_recorded()
    {
        new Store(root).Init();
        var inspection = new Signal("batch-1", "quality-check", 22, 3, 1);
        Assert.Equal(inspection, Events.Observe(inspection));
        Assert.Equal(inspection, Events.Observe(inspection));
        Assert.Throws<InvalidDataException>(() => Events.Observe(inspection with { Passed = 21 }));
        Assert.Throws<InvalidDataException>(() => Events.Observe(inspection with { Id = "batch-2", Failed = -1 }));
        Assert.Throws<InvalidDataException>(() => Events.Observe(inspection with { Id = "batch-3", Skipped = null }));
        Assert.Equal(inspection, Assert.Single(Events.Pending()));
        Assert.Equal("batch-1.json", Path.GetFileName(Assert.Single(Directory.GetFiles(Queue, "*.json"))));
        Assert.Equal(new Signal("batch-2", "quality-check"), Events.Observe("quality-check", "batch-2"));
    }

    [Fact]
    public void Observations_protect_local_reminders_even_with_custom_store_ignores()
    {
        new Store(root).Init();
        File.WriteAllText(Path.Join(root, ".atlas", ".gitignore"), "private/\n");
        var signal = Events.Observe("meeting", "a");
        var ignore = Path.Join(Queue, ".gitignore");
        Assert.Equal("*\n", File.ReadAllText(ignore));
        Assert.Empty(GitFixture.Run(root, "ls-files", "--others", "--exclude-standard", "--", ".atlas/.pending"));

        File.WriteAllText(ignore, "!*");
        Assert.Throws<InvalidDataException>(() => Events.Observe("meeting", "b"));
        Assert.Equal("!*", File.ReadAllText(ignore));
        Assert.Equal(signal, Assert.Single(Events.Pending()));
        if (OperatingSystem.IsWindows()) return;
        File.Delete(ignore);
        var target = Path.Join(root, "outside");
        File.CreateSymbolicLink(ignore, target);
        Assert.Throws<InvalidDataException>(() => Events.Observe("meeting", "b"));
        Assert.False(File.Exists(target));
        Assert.False(File.Exists(Path.Join(Queue, "b.json")));
    }

    [Fact]
    public void Unrelated_files_and_invalid_ids_are_never_overwritten_or_acknowledged()
    {
        new Store(root).Init();
        Assert.Throws<InvalidDataException>(() => Events.Observe("invalid kind", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "../atlas"));
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("../atlas"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "ghp_123456789012"));
        Assert.False(Directory.Exists(Queue));
        Directory.CreateDirectory(Queue);
        var path = Path.Join(Queue, "a.json");
        const string other = """{"id":"b","kind":"edit"}""";
        File.WriteAllText(path, other);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Assert.Equal(other, File.ReadAllText(path));
    }

    [Fact]
    public void Links_cannot_redirect_reminders_or_acknowledgements()
    {
        if (OperatingSystem.IsWindows()) return;
        new Store(root).Init();
        Directory.CreateSymbolicLink(Queue, root);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Directory.Delete(Queue);
        Directory.CreateDirectory(Queue);
        var target = Path.Join(root, "outside");
        File.CreateSymbolicLink(Path.Join(Queue, "a.json"), target);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Assert.False(File.Exists(target));
    }
}
