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
        new(id, "procedure", "renderer", "Fence", "Release GPUBuffer 🎨", "test case 42", "test");

    [Fact]
    public void Context_is_budgeted_in_utf8_bytes()
    {
        store.Save(Sample("active"));
        Assert.Single(query.Search("gpu buffer"));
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
    public void Source_labels_warn_without_hiding_the_lesson()
    {
        var entry = Sample("catalog") with { Path = "lib/quarterly.go", Revision = "Spring edition" };
        store.Save(entry);
        Assert.Equal(entry, Assert.Single(query.Search("lib")));
        Assert.Equal(entry, Assert.Single(query.Search("go")));
        Assert.Equal("unverified-source", Assert.Single(query.Verify()).Code);
        var context = query.Context("fence", 1024);
        Assert.Contains("unverified-source [catalog]", context);
        Assert.Contains(entry.Body, context);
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
        Assert.Throws<InvalidDataException>(() => query.Verify("unknown-revision"));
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
        Assert.Empty(copy.Verify());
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
        Assert.Equal(["first", "second"], query.Verify().Select(x => x.Id));
    }

    [Theory]
    [InlineData("question")]
    [InlineData("hypothesis")]
    public void Unresolved_ideas_are_searchable_but_cannot_become_advice_or_override_decisions(string kind)
    {
        var decision = Sample("known") with { Key = "release", Choice = "delay" };
        var idea = Sample("thought") with { Kind = kind, Body = "Try an earlier release?" };
        store.Save(decision);
        store.Save(idea);
        Assert.Equal(idea, Assert.Single(query.Search("earlier")));
        Assert.Empty(query.Context("earlier", 1024));
        var context = query.Context("", 1024);
        Assert.Contains(decision.Body, context);
        Assert.DoesNotContain(idea.Body, context);
        Assert.Throws<InvalidDataException>(() => store.Save(idea with { Key = "release", Choice = "now" }, Store.Version(idea)));
        Assert.Throws<InvalidDataException>(() => store.Save(idea with { Supersedes = decision.Id }, Store.Version(idea)));
        Assert.Empty(query.Verify());
    }

    [Fact]
    public void Searching_for_a_resolved_question_can_find_the_answer()
    {
        store.Save(Sample("open") with { Kind = "question", Body = "What about VSync?" });
        Assert.Empty(query.Context("VSync", 1024));
        store.Save(Sample("answer") with { Kind = "correction", Supersedes = "open" });
        Assert.Contains("[answer]", query.Context("VSync", 1024));
    }

    [Fact]
    public void Corrections_cannot_quietly_drop_the_original_scope_or_conditions()
    {
        var first = Sample("early") with { When = new() { ["site"] = ["Paris", "Lyon"] } };
        store.Save(first);
        var next = first with { Id = "later", Supersedes = first.Id, Body = "Wait one frame." };
        Assert.Throws<InvalidDataException>(() => store.Save(next with { Scope = "other" }));
        Assert.Throws<InvalidDataException>(() => store.Save(next with { When = new() { ["site"] = ["Tokyo"] } }));
        store.Save(next with { When = new() { ["SITE"] = ["lyon", "PARIS"] } });
        Assert.Contains("[later]", query.Context("GPUBuffer", 1024, facts: new Dictionary<string, string> { ["site"] = "Paris" }));
    }

    [Fact]
    public void Corrections_take_effect_immediately_and_old_search_terms_reach_the_latest_choice()
    {
        var old = Sample("first") with { Key = "policy", Choice = "immediate" };
        var next = old with { Id = "second", Body = "Keep allocated.", Choice = "later", Supersedes = old.Id };
        var last = next with { Id = "third", Body = "Release on demand.", Choice = "manual", Supersedes = next.Id };
        store.Save(old);
        store.Save(next);
        store.Save(last);
        var result = query.Context("GPUBuffer", 1024);
        Assert.Contains(last.Body, result);
        Assert.DoesNotContain(old.Body, result);
        Assert.DoesNotContain(next.Body, result);
        Assert.Empty(query.Verify());
    }

    [Fact]
    public void Same_choice_or_unkeyed_information_does_not_dispute_a_decision()
    {
        var decision = Sample("known") with { Key = "release", Choice = "delay" };
        store.Save(decision);
        store.Save(decision with { Id = "related", Body = "More evidence" });
        store.Save(Sample("unkeyed") with { Body = "Other details" });
        Assert.All(query.Verify(), finding => Assert.Equal("duplicate", finding.Code));
        Assert.Contains(decision.Body, query.Context("", 1024));
    }
}
