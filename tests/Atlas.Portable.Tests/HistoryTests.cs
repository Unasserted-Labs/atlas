using Atlas.Tests;

namespace Atlas.Portable.Tests;

public sealed class HistoryTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-history-").FullName;
    private readonly Store store;
    private readonly Query query;
    private static readonly Lesson Policy = new("seating", "procedure", "Bookings", "Layout",
        "Allow space for aisles.", "Facilities handbook", "policy", "accepted");

    public HistoryTests()
    {
        store = new Store(root);
        store.Init();
        query = new Query(root);
    }

    public void Dispose() => Directory.Delete(root, true);

    private static void Commit(string directory, string message)
    {
        GitFixture.Run(directory, "add", "--", ".");
        GitFixture.Run(directory, "commit", "-m", message);
    }

    [Fact]
    public void Historical_reads_check_the_manifest_at_that_revision()
    {
        File.WriteAllText(Path.Join(root, ".atlas", "atlas.json"), """{"schema":99}""");
        Commit(root, "unsupported schema");
        Assert.Empty(query.All("HEAD~1"));
        Assert.Throws<InvalidDataException>(() => query.All("HEAD"));
    }

    [Fact]
    public void Store_history_includes_metadata_and_records_but_excludes_unrelated_commits()
    {
        var first = GitFixture.Run(root, "rev-parse", "HEAD");
        File.WriteAllText(Path.Join(root, "guide.txt"), "Other project content");
        Commit(root, "unrelated change");
        store.Save(Policy);
        Commit(root, "add policy");

        var log = new GitHistory(root).StoreHistory();
        Assert.Contains(first, log);
        Assert.Contains("add policy", log);
        Assert.DoesNotContain("unrelated change", log);
        Assert.DoesNotContain(first, query.History(Policy.Id));
    }

    [Fact]
    public void An_unborn_branch_has_empty_history_but_missing_or_broken_repositories_raise_errors()
    {
        var history = new GitHistory(root);
        Directory.Move(Path.Join(root, ".git"), Path.Join(root, "saved"));
        Assert.Throws<InvalidDataException>(history.StoreHistory);
        Assert.Throws<InvalidDataException>(() => query.History(Policy.Id));

        GitFixture.Run(root, "init", "--template=", "--initial-branch=fresh");
        store.Init();
        Assert.Empty(history.StoreHistory());
        Assert.Empty(query.History(Policy.Id));

        File.WriteAllText(Path.Join(root, ".git", "refs", "heads", "fresh"), new string('a', 40) + "\n");
        Assert.Throws<InvalidDataException>(history.StoreHistory);
        Assert.Throws<InvalidDataException>(() => query.History(Policy.Id));
    }

    [Fact]
    public void History_reads_committed_records_without_touching_the_index_or_working_files()
    {
        store.Save(Policy);
        var other = Policy with { Id = "art", Body = "Check 🎨 supplies." };
        store.Save(other);
        Commit(root, "first records");
        var before = GitFixture.Run(root, "rev-parse", "HEAD");
        var edited = Policy with { Body = "Leave two aisles." };
        store.Save(edited, Store.Version(Policy));
        Commit(root, "edit seating");
        var staged = edited with { Body = "Draft for review." };
        store.Save(staged, Store.Version(edited));
        GitFixture.Run(root, "add", ".atlas");
        var draft = staged with { Body = "Work in progress." };
        store.Save(draft, Store.Version(staged));

        Assert.Equal([other, Policy], query.All(before));
        Assert.Contains(Policy.Body, query.Context("layout", 1024, "HEAD~1"));
        Assert.Contains(edited, query.Search("layout", "HEAD"));
        var log = query.History(Policy.Id);
        Assert.Contains(before, log);
        Assert.Contains("edit seating", log);
        Assert.DoesNotContain("edit seating", query.History(other.Id));
        Assert.Contains(draft, store.ReadAll());
        Assert.Contains(staged.Body, GitFixture.Run(root, "show", ":.atlas/records/seating.md"));
    }

    [Fact]
    public void Nested_store_history_is_scoped_to_its_directory_and_worktree()
    {
        store.Save(Policy);
        Commit(root, "outer policy");
        const string folder = "training [team]";
        var nested = new Store(Directory.CreateDirectory(Path.Join(root, folder)).FullName);
        nested.Init();
        var teamPolicy = Policy with { Body = "Leave the front row free." };
        nested.Save(teamPolicy);
        Commit(root, "team policy");

        var linked = Path.Join(root, "linked");
        GitFixture.Run(root, "worktree", "add", "--detach", linked, "HEAD");
        var path = Path.Join(linked, folder);
        var localPolicy = teamPolicy with { Body = "Reserve the first two rows." };
        new Store(path).Save(localPolicy, Store.Version(teamPolicy));
        Commit(path, "linked policy");

        var local = new Query(path);
        Assert.Equal(localPolicy, Assert.Single(local.All("HEAD")));
        Assert.Equal(teamPolicy, Assert.Single(local.All("HEAD~1")));
        Assert.Empty(local.All("HEAD~2"));
        Assert.Equal(Policy, Assert.Single(query.All("HEAD")));
        var log = local.History(Policy.Id);
        Assert.Contains("linked policy", log);
        Assert.Contains("team policy", log);
        Assert.DoesNotContain("outer policy", log);
        Assert.DoesNotContain("linked policy", new Query(Path.Join(root, folder)).History(Policy.Id));
        Assert.Equal(log, new GitHistory(path).StoreHistory());
        Assert.DoesNotContain("team policy", new GitHistory(root).StoreHistory());
    }

    [Fact]
    public void History_rejects_unsafe_names_and_snapshots_require_resolved_commit_ids()
    {
        Assert.Throws<ArgumentException>(() => query.All("--help"));
        Assert.Throws<InvalidDataException>(() => query.History("../sample"));
        var history = new GitHistory(root);
        foreach (var name in new[] { "main", "--help", "deadbeef", new string('a', 39) + "x" })
            Assert.Throws<InvalidDataException>(() => history.ReadAt(name));
    }
}
