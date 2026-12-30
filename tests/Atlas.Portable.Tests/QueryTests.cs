using System.Text;

namespace Atlas.Portable.Tests;

public sealed class QueryTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-query-").FullName;
    private readonly Store store;
    private readonly Query query;

    public QueryTests()
    {
        store = new Store(root);
        store.Init();
        query = new Query(root);
    }

    public void Dispose() => Directory.Delete(root, true);

    private static Lesson Sample(string id) =>
        new(id, "procedure", "renderer", "Fence", "Release GPUBuffer 🎨", "test case 42", "test", "accepted");

    [Fact]
    public void Context_is_budgeted_in_utf8_bytes_and_does_not_return_other_states()
    {
        store.Save(Sample("active"));
        foreach (var status in new[] { "proposed", "challenged", "superseded", "rejected", "archived" })
            store.Save(Sample(status) with { Status = status });
        Assert.Equal(6, query.Search("gpu buffer").Count);
        Assert.Empty(query.Context("irrelevant", 500));
        var result = query.Context("gpu buffer", 1024);
        Assert.Contains("[active]", result);
        Assert.Contains("🎨", result);
        Assert.Single(result.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        var size = Encoding.UTF8.GetByteCount(result);
        Assert.Equal(result, query.Context("GPU buffer gpu", size));
        for (var budget = 0; budget < size; budget += 7)
            Assert.True(Encoding.UTF8.GetByteCount(query.Context("GPU buffer", budget)) <= budget);
        Assert.Throws<ArgumentOutOfRangeException>(() => query.Context("", -1));
    }

    [Fact]
    public void Source_labels_remain_searchable_without_a_source_adapter()
    {
        var entry = Sample("catalog") with { Path = "lib/quarterly.go", Revision = "Spring edition" };
        store.Save(entry);
        Assert.Equal(entry, Assert.Single(query.Search("lib")));
        Assert.Equal(entry, Assert.Single(query.Search("go")));
        Assert.Equal("unverified-source", Assert.Single(query.Audit()).Code);
        var context = query.Context("fence", 1024);
        Assert.Contains("unverified-source [catalog]", context);
        Assert.DoesNotContain("Release", context);
        var issues = new Contributions(root).Reconcile(apply: true);
        Assert.Equal("unverified-source", Assert.Single(issues).Code);
        Assert.Equal(entry, Assert.Single(store.ReadAll()));
    }

    [Fact]
    public void Default_history_uses_the_initial_commit_and_rejects_unknown_revisions()
    {
        store.Save(Sample("current"));
        Assert.Empty(query.History("current"));
        Assert.Empty(query.All("HEAD"));
        Assert.Empty(query.Context("fence", 1024, "HEAD"));
        Assert.Throws<InvalidDataException>(() => query.All("unknown-revision"));
        Assert.Throws<InvalidDataException>(() => query.Context("fence", 1024, "unknown-revision"));
        Assert.Throws<InvalidDataException>(() => query.Audit("unknown-revision"));
        Assert.Contains("[current]", query.Context("fence", 1024));
    }

    [Fact]
    public void Current_reads_still_work_on_files_copied_without_git()
    {
        var lesson = Sample("current");
        store.Save(lesson);
        var git = Path.Join(root, ".git");
        Directory.Move(git, Path.Join(root, "saved-history"));
        var copy = new Query(root);
        Assert.Equal(lesson, Assert.Single(copy.Search("fence")));
        Assert.Contains("[current]", copy.Context("fence", 1024));
        Assert.Empty(copy.Audit());
        Assert.Throws<InvalidDataException>(() => copy.All("HEAD"));
        Assert.False(Directory.Exists(git));
    }

    [Fact]
    public void An_unmatched_alternative_can_block_advice_but_other_scopes_are_independent()
    {
        var first = Sample("first") with { Key = "policy", Choice = "immediate", Body = "Dispose instantly." };
        store.Save(first);
        store.Save(first with { Id = "second", Choice = "defer", Body = "Keep allocated." });
        store.Save(first with { Id = "other", Scope = "ui" });
        var context = query.Context("immediate", 1024);
        Assert.Contains("conflict [first]", context);
        Assert.Contains("[second]", context);
        Assert.Contains("[other]", context);
        Assert.Equal(1, context.Split("Dispose instantly.").Length - 1);
        Assert.Equal(["first", "second"], query.Audit().Select(x => x.Id));
    }

    [Fact]
    public void A_pending_reversal_warns_only_in_the_affected_scope_until_review()
    {
        var accepted = Sample("v1") with { Key = "policy", Choice = "now" };
        var other = accepted with { Id = "other", Scope = "cpu", Body = "Other guidance" };
        var proposed = accepted with { Id = "v2", Status = "proposed", Choice = "later", Body = "Untrusted draft" };
        store.Save(accepted);
        store.Save(other);
        store.Save(proposed);

        var report = query.Context("", 1024);
        Assert.Contains("pending-change [v1]", report);
        Assert.Contains("[v2]", report);
        Assert.Contains(other.Body, report);
        Assert.DoesNotContain(accepted.Body, report);
        Assert.DoesNotContain(proposed.Body, report);
        var changes = new Contributions(root);
        Assert.Equal("pending-change", Assert.Single(changes.Reconcile(true)).Code);
        Assert.Equal(accepted, query.All().Single(x => x.Id == "v1"));

        changes.Review("v2", "rejected", Store.Version(proposed));
        Assert.Empty(query.Audit());
        Assert.Contains(accepted.Body, query.Context("", 1024));
    }

    [Fact]
    public void Same_choice_or_unkeyed_drafts_do_not_dispute_an_accepted_choice()
    {
        var accepted = Sample("known") with { Key = "release", Choice = "delay" };
        store.Save(accepted);
        store.Save(accepted with { Id = "related", Status = "proposed", Body = "More evidence" });
        store.Save(Sample("unkeyed") with { Status = "proposed" });
        Assert.Empty(query.Audit());
        Assert.Contains(accepted.Body, query.Context("", 1024));
    }
}
