namespace Atlas.Portable.Tests;

public sealed class ContributionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    private readonly Contributions changes;
    private static readonly Lesson sample = new("storage", "decision", "data", "Lifetime",
        "Keep temporary data in memory.", "Design meeting", "maintainer", EventId: "meeting-1");

    public ContributionTests()
    {
        new Store(root).Init();
        changes = new Contributions(root);
    }

    [Fact]
    public void Drafts_require_a_version_to_update_and_review_preserves_legacy_metadata()
    {
        var proposal = changes.Contribute(sample);
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample));
        var update = sample with { Body = "Only when offline." };
        var amended = changes.Contribute(update, Store.Version(proposal));
        Assert.Equal(sample.EventId, amended.EventId);
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample, Store.Version(proposal)));
        Assert.Throws<InvalidDataException>(() => changes.Review("storage", "accepted", Store.Version(proposal)));
        Assert.Empty(new Query(root).Context("", 1000));
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample with { Status = "accepted" }));
        var accepted = changes.Review("storage", "accepted", Store.Version(amended));
        Assert.Contains(update.Body, new Query(root).Context("", 1000));
        Assert.Equal(sample.EventId, accepted.EventId);
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample, Store.Version(accepted)));
        Assert.Throws<InvalidDataException>(() => changes.Review("storage", "challenged", Store.Version(amended)));
        var retired = changes.Review("storage", "superseded", Store.Version(accepted));
        Assert.Throws<InvalidDataException>(() => changes.Review("storage", "accepted", Store.Version(retired)));
        Assert.Equal("archived", changes.Review("storage", "archived", Store.Version(retired)).Status);
    }

    [Fact]
    public void Conflicts_stay_blocked_until_explicit_review_even_if_one_file_is_locked()
    {
        var one = sample with { Key = "disk", Choice = "no" };
        var store = new Store(root);
        store.Save(one with { Status = "accepted" });
        store.Save(one with { Id = "backup", Choice = "yes", Body = "Persist.", Status = "accepted" });
        File.WriteAllText(Path.Join(root, ".atlas", "records", "storage.md.lock"), "");
        Assert.Equal(2, new Query(root).Verify().Count);
        Assert.All(new Store(root).ReadAll(), x => Assert.Equal("accepted", x.Status));
        var brief = new Query(root).Context("", 1024);
        Assert.Contains("conflict", brief);
        Assert.DoesNotContain("Persist.", brief);
        Assert.DoesNotContain(one.Body, brief);
    }

    [Fact]
    public void Duplicate_proposals_and_amendments_to_unknown_ids_are_rejected()
    {
        changes.Contribute(sample);
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample with { Id = "other" }));
        Assert.Throws<InvalidDataException>(() => changes.Contribute(sample with { Id = "new" }, "missing"));
        Assert.Throws<InvalidDataException>(() => changes.Review("storage", "archived", Store.Version(sample)));
    }

    public void Dispose() => Directory.Delete(root, true);
}
