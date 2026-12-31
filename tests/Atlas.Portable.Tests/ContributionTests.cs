namespace Atlas.Portable.Tests;

public sealed class ContributionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    private readonly Store store;
    private static readonly Lesson sample = new("storage", "decision", "data", "Lifetime",
        "Keep temporary data in memory.", "Design meeting", "maintainer", EventId: "meeting-1");

    public ContributionTests()
    {
        store = new Store(root);
        store.Init();
    }

    [Fact]
    public void Direct_edits_are_immediately_visible_and_require_the_current_version()
    {
        var query = new Query(root);
        store.Save(sample);
        Assert.Contains(sample.Body, query.Context("", 1000));
        Assert.Throws<InvalidDataException>(() => store.Save(sample));
        var update = sample with { Body = "Only when offline." };
        store.Save(update, Store.Version(sample));
        var amended = Assert.Single(query.All());
        Assert.Equal(sample.EventId, amended.EventId);
        Assert.Throws<InvalidDataException>(() => store.Save(sample, Store.Version(sample)));
        Assert.Contains(update.Body, query.Context("", 1000));
        Assert.DoesNotContain(sample.Body, query.Context("", 1000));
        Assert.Equal(update, Assert.Single(query.All()));
        Assert.Empty(query.All("HEAD"));
    }

    [Fact]
    public void Conflicting_choices_are_withheld_even_if_one_file_is_locked()
    {
        var one = sample with { Key = "disk", Choice = "no" };
        store.Save(one);
        store.Save(one with { Id = "backup", Choice = "yes", Body = "Persist." });
        File.WriteAllText(Path.Join(root, ".atlas", "records", "storage.md.lock"), "");
        Assert.Equal(2, new Query(root).Verify().Count);
        var brief = new Query(root).Context("", 1024);
        Assert.Contains("conflict", brief);
        Assert.DoesNotContain("Persist.", brief);
        Assert.DoesNotContain(one.Body, brief);
    }

    [Fact]
    public void Duplicate_lessons_and_edits_to_unknown_ids_are_rejected()
    {
        store.Save(sample);
        Assert.Throws<InvalidDataException>(() => store.Save(sample with { Id = "other" }));
        Assert.Throws<InvalidDataException>(() => store.Save(sample with { Id = "new", Body = "Missing" }, "missing"));
    }

    [Fact]
    public void Reversing_a_change_can_restore_the_original_wording()
    {
        store.Save(sample);
        var second = sample with { Id = "disk", Body = "Save it to disk.", Supersedes = sample.Id };
        store.Save(second);
        store.Save(sample with { Id = "back", Supersedes = second.Id });
        store.Save(sample with { Evidence = "Original meeting notes" }, Store.Version(sample));
        Assert.Throws<InvalidDataException>(() => store.Save(sample with { Id = "copy" }));
        var query = new Query(root);
        Assert.Empty(query.Verify());
        Assert.Contains("[back]", query.Context("disk", 1024));
    }

    public void Dispose() => Directory.Delete(root, true);
}
