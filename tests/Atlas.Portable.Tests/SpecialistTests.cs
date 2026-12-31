using Atlas.Tests;

namespace Atlas.Portable.Tests;

public sealed class SpecialistTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-specialists-").FullName;
    private readonly Store store;
    private readonly Query query;
    private static readonly Specialist Rooms = new("rooms", "Rooms", "Buildings", ["Venues"], ["sites/locations"]);
    private static readonly Specialist Seats = new("seats", "Seats", "", [], [], "rooms");
    private static readonly Lesson Policy = new("aisles", "requirement", "Bookings", "Early exit",
        "Check exit capacity.", "Handbook", "policy", "plan", "early", Specialists: ["rooms", "seats"]);

    public SpecialistTests()
    {
        store = new(root);
        query = new(root);
        store.Init();
        store.SaveSpecialist(Rooms);
        store.SaveSpecialist(Seats);
    }

    public void Dispose() => Directory.Delete(root, true);

    private static void Commit(string path, string subject)
    {
        GitFixture.Run(path, "add", "--", ".atlas");
        GitFixture.Run(path, "commit", "-m", subject);
    }

    [Fact]
    public void Large_multilingual_records_and_metadata_round_trip_without_changing_schema()
    {
        var lesson = Policy with
        {
            Body = new string('界', 32000),
            When = new() { ["room"] = ["studio", "lab"] },
            Sources = Enumerable.Range(0, 128).Select(i => new string('会', 509) + $"{i:000}").ToArray(),
            SourceOrigin = "Published handbook", AppliesWhen = "During rehearsals", Limitations = "Room 1 only.",
            Check = "Check the seating plan", Dirty = false, Created = DateTime.UnixEpoch, Author = "owner"
        };
        store.Save(lesson);
        var read = Assert.Single(store.ReadAll());
        Assert.Equal(Store.Version(lesson), Store.Version(read));
        Assert.Contains("\"schema\": 1", Store.Render(read));
        Assert.Single(query.Search("Venues"));
        Assert.Single(query.Search("sites/locations"));
        Assert.Contains("needs-facts", query.Context("buildings", 4096));
        Assert.DoesNotContain("During rehearsals", query.Context("buildings", 4096));
        var facts = new Dictionary<string, string> { ["ROOM"] = "Lab" };
        var result = query.Context("buildings", 200_000, facts: facts);
        Assert.Contains(lesson.Limitations, result);
        Assert.Contains(lesson.Check, result);
        Assert.Empty(query.Context("buildings", 4096, facts: facts));
        Assert.Throws<InvalidDataException>(() => Store.Validate(lesson with { Sources = [..lesson.Sources, "overflow"] }));
    }

    [Fact]
    public void Graph_checks_reject_missing_parents_duplicates_cycles_stale_writes_and_unsafe_fields()
    {
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms with { ParentId = "seats" }, Store.Version(Rooms)));
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms with { Id = "other", Name = "ROOMS" }));
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms with { Id = "other", ParentId = "bad", Name = "Other" }));
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms with { Aliases = ["password=hidden"] }, Store.Version(Rooms)));
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms with { Paths = ["../project"] }, Store.Version(Rooms)));
        store.SaveSpecialist(Rooms with { Name = "Studios" }, Store.Version(Rooms));
        Assert.Throws<InvalidDataException>(() => store.SaveSpecialist(Rooms, Store.Version(Rooms)));
        foreach (var bad in new[] {
            Policy with { Specialists = ["unknown"] }, Policy with { Specialists = ["rooms","rooms"] },
            Policy with { Supersedes = "aisles" }, Policy with { Kind = "correction" },
            Policy with { When = new() { ["loc"] = ["east"], ["LOC"] = ["west"] } },
            Policy with { When = new() { ["type"] = ["email", "EMAIL"] } },
            Policy with { When = new() { ["type"] = ["password=hidden"] } },
            Policy with { SourceOrigin = "token=hidden" }, Policy with { Author = "/tmp/author" },
            Policy with { Check = "file:///private" }, Policy with { Sources = ["../../machine"] },
            Policy with { Sources = [new string('a', 513)] }
        })
            Assert.Throws<InvalidDataException>(() => store.Save(bad));
        Assert.Empty(store.ReadAll());
    }

    [Fact]
    public void Corrections_follow_prior_terms_across_shared_specialists_and_at_each_revision()
    {
        store.Save(Policy);
        Commit(root, "original");
        var revised = Policy with
        {
            Id = "revised", Kind = "correction", Supersedes = Policy.Id, Choice = "delayed",
            Body = "Keep the route clear.", Title = "Contingency"
        };
        Assert.Throws<InvalidDataException>(() => store.Save(revised with { Specialists = ["rooms"] }));
        Assert.Throws<InvalidDataException>(() => store.Save(revised with { Scope = "Unrelated" }));
        Assert.Throws<InvalidDataException>(() => store.Save(revised with { Key = "other" }));
        store.Save(revised);
        Assert.Contains(query.Inspect("capacity").Records, x => x.Id == revised.Id);
        var currentFiles = query.Context("capacity", 4096);
        Assert.Contains(revised.Body, currentFiles);
        Assert.DoesNotContain(Policy.Body, currentFiles);
        Commit(root, "corrected");
        Assert.Equal([revised.Id, Policy.Id], query.Search("capacity").Select(l => l.Id));
        foreach (var topic in new[] { "seats", "Venues" })
        {
            var current = query.Context("capacity", 4096, "HEAD", specialist: topic);
            Assert.Contains(revised.Body, current);
            Assert.DoesNotContain(Policy.Body, current);
            Assert.Contains(Policy.Body, query.Context("capacity", 4096, "HEAD~1", specialist: topic));
        }
        Assert.Empty(query.Verify());
        Assert.Throws<InvalidDataException>(() => store.Save(revised with { Id = "parallel" }));
        File.Delete(Path.Combine(root, ".atlas", "specialists", "rooms.json"));
        Assert.Throws<InvalidDataException>(() => query.Verify());
        Assert.Throws<InvalidDataException>(() => query.Inspect(""));
        Assert.Empty(query.Verify("HEAD"));
    }

    [Fact]
    public void Disjoint_conditions_do_not_conflict_and_insufficient_facts_do_not_leak_qualifications()
    {
        store.Save(Policy with { When = new() { ["layout"] = ["open"] } });
        store.Save(Policy with { Id = "alternate", When = new() { ["layout"] = ["classroom"] },
            Body = "Keep seats apart.", Choice = "late", Limitations = "Private qualification" });
        Assert.Empty(query.Verify());
        var unknown = query.Context("", 4096);
        Assert.Contains("needs-facts", unknown);
        Assert.Contains("layout", unknown);
        Assert.DoesNotContain(Policy.Title, unknown);
        Assert.DoesNotContain("Private qualification", unknown);
        var result = query.Context("", 4096, facts: new Dictionary<string, string> { ["Layout"] = "OPEN" });
        Assert.Contains(Policy.Body, result);
        Assert.DoesNotContain("apart", result);
        Assert.Empty(query.Context("", 4096, facts: new Dictionary<string, string> { ["layout"] = "outdoors" }));
        Assert.Throws<InvalidDataException>(() => query.Context("", 4096,
            facts: new Dictionary<string, string> { ["key"] = "a", ["KEY"] = "a" }));
    }

    [Fact]
    public void Dependency_pins_are_offline_scoped_and_guarded_against_stale_edits()
    {
        store.Save(Policy);
        var source = Directory.CreateDirectory(Path.Join(root, "publisher")).FullName;
        var remote = new Store(source);
        remote.Init();
        remote.SaveSpecialist(Rooms);
        remote.SaveSpecialist(Seats);
        var alternative = Policy with { Title = "Late booking", Body = "Use a second hall.", Choice = "late",
            When = new() { ["layout"] = ["closed"] }, Specialists = ["seats"] };
        remote.Save(alternative);
        remote.Save(Policy with { Id = "other", Scope = "Other", Specialists = ["rooms"], Body = "Restricted unrelated note." });
        Commit(source, "published");
        var pin = store.AddDependency("team", source, "HEAD", "seats");
        Commit(root, "pin");
        Assert.Equal(pin, Assert.Single(query.Dependencies()));
        var copy = Path.Join(root, ".atlas", "dependencies", "team.md");
        var markdown = File.ReadAllText(copy);
        Assert.Contains(alternative.Body, markdown);
        Assert.DoesNotContain("Restricted", markdown);
        Assert.DoesNotContain("\"status\"", markdown);
        Assert.DoesNotContain(source, markdown);
        Assert.Single(store.ReadAll());
        Assert.Equal(2, query.All().Count);
        var changed = alternative with { Body = "Call the coordinator.", Choice = "early" };
        remote.Save(changed, Store.Version(alternative));
        Commit(source, "new arrangement");
        Assert.Contains(alternative.Body, query.All().Single(l => l.Id.Contains('#')).Body);

        // A remote exception with different words blocks the local match before ranking.
        var undecided = query.Context("capacity", 4096, specialist: "rooms");
        Assert.Contains("needs-facts", undecided);
        Assert.DoesNotContain(Policy.Body, undecided);
        var facts = new Dictionary<string, string> { ["layout"] = "closed" };
        var conflict = query.Context("capacity", 4096, facts: facts, specialist: "rooms");
        Assert.Contains("conflict", conflict);
        Assert.Contains($"team@{pin.Revision}#aisles", conflict);
        Assert.DoesNotContain(Policy.Body, conflict);
        Assert.DoesNotContain(alternative.Body, conflict);
        facts["layout"] = "open";
        Assert.Contains(Policy.Body, query.Context("capacity", 4096, facts: facts));
        Assert.Throws<InvalidDataException>(() => store.AddDependency("team", source, "HEAD", "seats", true, "stale"));
        var update = store.AddDependency("team", source, "HEAD", update: true, expected: pin.Digest);
        Assert.Equal("seats", update.SpecialistId);
        Assert.DoesNotContain("Restricted", File.ReadAllText(copy));
        Assert.NotEqual(pin.Digest, update.Digest);
        Directory.Delete(source, true);
        Assert.Equal(pin, Assert.Single(query.Dependencies("HEAD")));
        Assert.Equal(update, Assert.Single(query.Dependencies()));
        Assert.Throws<InvalidDataException>(() => store.RemoveDependency("team", pin.Digest));
        var updatedText = File.ReadAllText(copy);
        File.WriteAllText(copy, updatedText.Replace("Call the coordinator.", "Call the wrong party."));
        Assert.Throws<InvalidDataException>(() => query.Verify());
        File.WriteAllText(copy, updatedText.Replace("\n", "\r\n"));
        store.RemoveDependency("team", update.Digest);
        Assert.Empty(query.Dependencies());
        Assert.Single(query.Dependencies("HEAD"));
    }

    [Fact]
    public void Narrowing_a_pin_cannot_hide_an_unresolved_decision_but_disjoint_conditions_are_safe()
    {
        var source = Directory.CreateDirectory(Path.Join(root, "publisher")).FullName;
        var remote = new Store(source);
        remote.Init();
        remote.SaveSpecialist(Rooms);
        remote.SaveSpecialist(Seats);
        remote.Save(Policy with { Specialists = ["seats"], When = new() { ["layout"] = ["open"] } });
        Commit(source, "initial");
        var original = store.AddDependency("team", source, "HEAD", "seats");
        var other = Policy with { Id = "other", Choice = "late", Specialists = ["rooms"], Body = "Wait until closing." };
        remote.Save(other);
        Commit(source, "conflict outside selection");
        Assert.Throws<InvalidDataException>(() => store.AddDependency("team", source, "HEAD", update: true));
        Assert.Equal(original, Assert.Single(query.Dependencies()));
        remote.Save(other with { When = new() { ["layout"] = ["closed"] } }, Store.Version(other));
        Commit(source, "clarified exception");
        var updated = store.AddDependency("team", source, "HEAD", update: true);
        Assert.NotEqual(original, updated);
        Assert.DoesNotContain(other.Body, File.ReadAllText(Path.Join(root, ".atlas", "dependencies", "team.md")));
    }

    [Fact]
    public void An_unlabelled_store_can_be_pinned_without_a_git_installation_for_subsequent_reads()
    {
        var source = Directory.CreateDirectory(Path.Join(root, "unlabelled")).FullName;
        var remote = new Store(source);
        remote.Init();
        remote.Save(Policy with { Specialists = null });
        Commit(source, "published");
        Assert.Throws<InvalidDataException>(() => store.AddDependency("team", "https://example.org", "HEAD"));
        Assert.Throws<InvalidDataException>(() => store.AddDependency("../team", source, "HEAD"));
        Assert.Throws<InvalidDataException>(() => store.AddDependency("team", source, "HEAD", "missing"));
        Assert.Throws<ArgumentException>(() => store.AddDependency("team", source, "--help"));
        store.AddDependency("team", source, "HEAD");
        Directory.Delete(source, true);
        Directory.Move(Path.Join(root, ".git"), Path.Join(root, "hidden-history"));
        Assert.Contains(Policy.Body, query.Context("capacity", 4096));
        Assert.Single(query.Dependencies());
    }
}
