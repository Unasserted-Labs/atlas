using System.Diagnostics;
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
    public void Ranking_is_stable_and_honors_symbols_and_paths()
    {
        store.Save(Sample("zulu"));
        store.Save(Sample("alpha"));
        store.Save(Sample("third") with { Path = "src/Renderer/GPUBuffer.cs" });
        Assert.Equal(["alpha", "third", "zulu"], query.Search("fence").Select(x => x.Id).Order().ToArray());
        Assert.Equal(["alpha", "zulu"], query.Search("fence").Where(x => x.Id != "third").Select(x => x.Id));
        Assert.Equal("third", query.Search(@"src\Renderer\GPUBuffer.cs")[0].Id);
        Assert.Empty(query.Search("src/Unrelated.cs"));
        Assert.Contains(query.Audit(), x => x.Code == "duplicate");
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
    public void Sources_report_unavailable_files_and_links()
    {
        store.Save(Sample("gone") with { Path = "old/file.md" });
        Assert.Equal("missing-source", Assert.Single(query.Audit()).Code);
        Assert.DoesNotContain("Release", query.Context("fence", 1024));
        if (OperatingSystem.IsWindows()) return;
        Directory.CreateSymbolicLink(Path.Join(root, "old"), Path.Join(root, ".atlas"));
        Assert.Equal("unsafe-source", Assert.Single(query.Audit()).Code);
    }

    [Fact]
    public void Historical_reads_check_the_manifest_at_that_revision()
    {
        Git("init", "--template=");
        Commit("empty store");
        File.WriteAllText(Path.Join(root, ".atlas", "atlas.json"), """{"schema":99}""");
        Commit("unsupported schema");
        Assert.Empty(query.All("HEAD~1"));
        Assert.Throws<InvalidDataException>(() => query.All("HEAD"));
    }

    [Fact]
    public void History_and_snapshot_read_immutable_blobs_and_never_change_the_checkout()
    {
        Git("init", "--template=");
        var source = Path.Join(root, "sample file.md");
        File.WriteAllText(source, "v1");
        Commit("initial");
        var lesson = Sample("gpu") with { Path = "sample file.md", Revision = Git("rev-parse", "HEAD") };
        store.Save(lesson);
        store.Save(Sample("other") with { Body = "Another 🎨." });
        Commit("lesson");
        var before = Git("rev-parse", "HEAD");
        Assert.Empty(query.Audit());
        File.WriteAllText(source, "v2");
        Assert.Equal("stale-source", Assert.Single(query.Audit()).Code);
        store.Save(lesson with { Body = "Changed." }, Store.Version(lesson));
        Commit("edit");
        File.WriteAllText(source, "v3");
        Assert.Empty(query.Audit(before));
        Assert.Contains("Release", query.Context("fence", 1024, "HEAD~1"));
        Assert.Equal("stale-source", Assert.Single(query.Audit("HEAD")).Code);
        Assert.Equal(2, query.All(before).Count);
        Assert.Contains(before, query.History("gpu"));
        Assert.Contains("edit", query.History("gpu"));
        Assert.Equal("v3", File.ReadAllText(source));
        Assert.Throws<ArgumentException>(() => query.All("--help"));
        Assert.Throws<InvalidDataException>(() => query.History("../sample"));
    }

    [Fact]
    public void Explicit_crlf_checkout_matches_lf_blob_without_running_filters_but_edits_are_stale()
    {
        Git("init", "--template=");
        var file = Path.Join(root, "driver.txt");
        File.WriteAllText(Path.Join(root, ".gitattributes"), "driver.txt text eol=crlf\n");
        File.WriteAllText(file, "Résumé\nsecond\n");
        Commit("source");
        store.Save(Sample("driver") with { Path = "driver.txt", Revision = Git("rev-parse", "HEAD") });
        Commit("lesson");
        File.Delete(file);
        Git("checkout", "--", "driver.txt");
        Assert.Equal("Résumé\r\nsecond\r\n", File.ReadAllText(file));
        File.AppendAllText(Path.Join(root, ".gitattributes"), "driver.txt filter=unavailable\n");
        Git("config", "filter.unavailable.required", "true");
        Assert.Empty(query.Audit());
        Assert.Contains("[driver]", query.Context("fence", 1024));
        File.AppendAllText(file, "changed\r\n");
        Assert.Equal("stale-source", Assert.Single(query.Audit()).Code);
        Assert.Empty(query.Audit("HEAD"));
    }

    [Theory]
    [InlineData("text", "ordinary")]
    [InlineData("-text eol=crlf", "ordinary")]
    [InlineData("text eol=crlf", "binary\0payload")]
    public void CrLf_fallback_requires_explicit_text_and_crlf_and_rejects_binary_content(string attributes, string body)
    {
        Git("init", "--template=");
        var file = Path.Join(root, "driver.txt");
        File.WriteAllText(Path.Join(root, ".gitattributes"), $"driver.txt {attributes}\n");
        File.WriteAllText(file, body + "\n");
        Commit("source");
        store.Save(Sample("driver") with { Path = "driver.txt", Revision = Git("rev-parse", "HEAD") });
        File.WriteAllText(file, body + "\r\n");
        Assert.Equal("stale-source", Assert.Single(query.Audit()).Code);
    }

    private void Commit(string message)
    {
        Git("add", ".");
        Git("commit", "-m", message);
    }

    private string Git(params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var key in start.Environment.Keys.Where(x => x.StartsWith("GIT_")).ToArray())
            start.Environment.Remove(key);
        foreach (var arg in new[] { "-c", "user.name=Tests", "-c", "user.email=test@example.org",
            "-c", "commit.gpgSign=false", "-c", "core.autocrlf=false" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, process.StandardError.ReadToEnd());
        return stdout.Trim();
    }
}
