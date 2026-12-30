namespace Atlas.Portable.Tests;

public sealed class AdapterTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(root, true);

    private static readonly Lesson Policy = new("capacities", "procedure", "Bookings",
        "Room size", "Check the layout before quoting capacity.", "Facilities handbook", "policy",
        Path: "handbook:booking", Revision: "winter edition");

    private sealed class Handbook : IHistoryAdapter, ISourceAdapter
    {
        public int Lookups { get; private set; }

        public string Resolve(string revision)
        {
            Assert.Equal("previous", revision);
            Lookups++;
            return "winter edition";
        }

        public IReadOnlyList<Lesson> ReadAt(string revision)
        {
            Assert.Equal("winter edition", revision);
            return [Policy with { Status = "accepted" }];
        }

        public string History(string id) => $"{id} was revised for the winter edition.";

        public void ValidateSource(Lesson lesson)
        {
            if (lesson.Path != Policy.Path) throw new InvalidDataException("Wrong handbook.");
        }

        public IEnumerable<Finding> CheckSources(IReadOnlyList<Lesson> records, string? revision)
        {
            var lesson = Assert.Single(records);
            ValidateSource(lesson);
            if (revision != lesson.Revision)
                yield return new(lesson.Id, "outdated-edition", "Check the current seating plan.");
        }
    }

    [Fact]
    public void A_named_edition_is_resolved_once_for_the_record_and_its_evidence()
    {
        var handbook = new Handbook();
        var query = new Query(root, handbook, handbook);
        Assert.Contains("Check the layout", query.Context("capacity", 4096, "previous"));
        Assert.Equal(1, handbook.Lookups);
        Assert.Contains("winter edition", query.History(Policy.Id));
        Assert.False(Directory.Exists(Path.Join(root, ".atlas")));
    }

    [Fact]
    public void A_source_adapter_can_validate_and_challenge_guidance_without_any_history_service()
    {
        var store = new Store(root);
        store.Init();
        var changes = new Contributions(root, sources: new Handbook());
        Assert.Throws<InvalidDataException>(() => changes.Contribute(Policy with { Path = "unrelated" }));
        Assert.Empty(store.ReadAll());
        changes.Contribute(Policy, accept: true);
        Assert.Equal("outdated-edition", Assert.Single(changes.Reconcile(false)).Code);
        Assert.Equal("accepted", Assert.Single(store.ReadAll()).Status);
        changes.Reconcile(true);
        Assert.Equal("challenged", Assert.Single(store.ReadAll()).Status);
    }
}
