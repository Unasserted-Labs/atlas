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
    public void Historical_requests_require_an_explicit_history_adapter()
    {
        store.Save(Sample("current"));
        Assert.Throws<InvalidOperationException>(() => query.History("current"));
        Assert.Throws<InvalidOperationException>(() => query.All("yesterday"));
        Assert.Throws<InvalidOperationException>(() => query.Context("fence", 1024, "yesterday"));
        Assert.Throws<InvalidOperationException>(() => query.Audit("yesterday"));
        Assert.Contains("[current]", query.Context("fence", 1024));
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
}
