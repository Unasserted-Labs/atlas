using Atlas.Adapters.Git;
using Atlas.Portable;
using Atlas.Tests;

namespace Atlas.Adapters.Tests;

public sealed class GitTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-git-").FullName;
    private readonly GitAdapter adapter;
    private readonly Store store;
    private readonly Query query;
    private string Queue => Path.Join(root, ".atlas", ".pending");

    public GitTests()
    {
        Git("init", "--template=");
        store = new Store(root);
        store.Init();
        adapter = new GitAdapter(root);
        query = new Query(root, sources: adapter);
    }

    public void Dispose() => Directory.Delete(root, true);

    private static Lesson Sample(string id) =>
        new(id, "procedure", "renderer", "Fence", "Release GPUBuffer 🎨", "test case 42", "test", "accepted");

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
    public void Verify_catches_abbreviated_draft_pins_without_changing_the_review_queue()
    {
        var manual = Sample("handwritten") with { Status = "proposed", Path = "example.txt", Revision = "c1e40df" };
        store.Save(manual);
        Commit("draft");
        Assert.Empty(query.Audit());
        Assert.Equal("unknown-revision", Assert.Single(query.Verify()).Code);
        Assert.Equal("unknown-revision", Assert.Single(query.Verify("HEAD")).Code);
        Assert.Empty(new Contributions(root, sources: adapter).Reconcile(true));
        Assert.Equal(manual, Assert.Single(query.All()));
        Assert.Empty(new Query(root).Verify());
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
    public void Source_checks_use_the_selected_revision_for_both_records_and_evidence()
    {
        var source = Path.Join(root, "sample file.md");
        File.WriteAllText(source, "v1");
        Commit("initial");
        var lesson = Sample("gpu") with { Path = "sample file.md", Revision = Git("rev-parse", "HEAD") };
        store.Save(lesson);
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
        Assert.Equal("v3", File.ReadAllText(source));
    }

    [Fact]
    public void Explicit_crlf_checkout_matches_lf_blob_without_running_filters_but_edits_are_stale()
    {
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
        var file = Path.Join(root, "driver.txt");
        File.WriteAllText(Path.Join(root, ".gitattributes"), $"driver.txt {attributes}\n");
        File.WriteAllText(file, body + "\n");
        Commit("source");
        store.Save(Sample("driver") with { Path = "driver.txt", Revision = Git("rev-parse", "HEAD") });
        File.WriteAllText(file, body + "\r\n");
        Assert.Equal("stale-source", Assert.Single(query.Audit()).Code);
    }

    [Fact]
    public void Commit_uses_only_head_and_git_ignores_pending_files()
    {
        Assert.Throws<InvalidDataException>(() => adapter.ObserveCommit());
        Assert.Empty(new Events(root).Pending());
        Git("commit", "--allow-empty", "-m", "private title");
        var signal = new Signal(Git("rev-parse", "--verify", "HEAD"), "commit");
        Assert.Equal(signal, adapter.ObserveCommit());
        Assert.Equal(signal, adapter.ObserveCommit());
        Assert.Equal(signal, Assert.Single(new Events(root).Pending()));
        Assert.Empty(Git("ls-files", "--others", "--exclude-standard", "--", ".atlas/.pending"));
        Assert.DoesNotContain("private", File.ReadAllText(Path.Join(Queue, signal.Id + ".json")));
    }

    [Fact]
    public void Reinstall_upgrades_only_the_exact_previous_hook_and_preserves_customizations()
    {
        var hook = Path.Join(root, ".git", "hooks", "post-commit");
        adapter.InstallHook();
        var current = File.ReadAllText(hook);
        Assert.Contains("atlas git observe commit", current);
        adapter.InstallHook();
        Assert.Equal(current, File.ReadAllText(hook));

        const string previous = """
            #!/bin/sh
            # ATLAS reminder only. No staged files, prompts, diffs or network access.
            test -f .atlas/atlas.json || exit 0
            git diff-tree --root -r --quiet HEAD -- . ':(exclude).atlas' && exit 0
            atlas-repo observe commit >/dev/null || echo "ATLAS could not record this commit." >&2
            exit 0
            """;
        File.WriteAllText(hook, previous.Replace("\r\n", "\n") + "\n");
        adapter.InstallHook();
        Assert.Equal(current, File.ReadAllText(hook));
        if (!OperatingSystem.IsWindows())
            Assert.True(File.GetUnixFileMode(hook).HasFlag(UnixFileMode.UserExecute));
        var customized = previous + "\n# team configuration\n";
        File.WriteAllText(hook, customized);
        Assert.Throws<InvalidDataException>(adapter.InstallHook);
        Assert.Equal(customized, File.ReadAllText(hook));
    }

    [Theory]
    [InlineData("dir/../other")]
    [InlineData(".git/config")]
    [InlineData("dir/.Git/HEAD")]
    [InlineData("folder//file")]
    [InlineData(@"C:\tmp")]
    [InlineData("/etc/hosts")]
    [InlineData("logs/con.txt")]
    [InlineData("file:stream")]
    [InlineData("*.cs")]
    public void Invalid_source_paths_never_reach_the_filesystem_or_git(string path)
    {
        var lesson = Sample("bad") with { Path = path, Revision = new string('a', 40) };
        Assert.Throws<InvalidDataException>(() => adapter.ValidateSource(lesson));
        Assert.Equal("unsafe-source", Assert.Single(adapter.CheckSources([lesson], null)).Code);
        // The revision does not exist, so trying to read its tree would fail.
        Assert.Equal("unsafe-source", Assert.Single(adapter.CheckSources([lesson], lesson.Revision)).Code);
    }

    [Theory]
    [InlineData("main")]
    [InlineData("--help")]
    [InlineData("deadbeef")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaax")]
    public void Pins_require_full_commit_ids_even_for_hand_edited_records(string pin)
    {
        var lesson = Sample("bad") with { Path = ".atlas/atlas.json", Revision = pin };
        var updates = new Contributions(root, sources: adapter);
        Assert.Throws<InvalidDataException>(() => updates.Contribute(lesson with { Status = "proposed" }));
        Assert.Empty(store.ReadAll());
        store.Save(lesson);
        Assert.Equal("unknown-revision", Assert.Single(query.Audit()).Code);
        Assert.DoesNotContain("Release", query.Context("fence", 1024));
        Assert.Throws<InvalidDataException>(() => adapter.CheckSources([lesson], pin).ToArray());
    }

    [Fact]
    public void Non_git_source_locators_remain_readable_but_are_never_followed_or_approved()
    {
        var lesson = Sample("outside") with { Path = "../private" };
        var changes = new Contributions(root, sources: adapter);
        var proposal = lesson with { Status = "proposed" };
        Assert.Throws<InvalidDataException>(() => changes.Contribute(proposal));
        store.Save(proposal);
        Assert.Throws<InvalidDataException>(() => changes.Review(proposal.Id, "accepted", Store.Version(proposal)));
        store.Save(lesson, Store.Version(proposal));
        Assert.Equal("unsafe-source", Assert.Single(query.Audit()).Code);
        Assert.DoesNotContain("Release", query.Context("fence", 1024));
        Assert.Equal("unsafe-source", Assert.Single(changes.Reconcile(true)).Code);
        Assert.Equal("challenged", Assert.Single(store.ReadAll()).Status);
    }

    private void Commit(string message)
    {
        Git("add", ".");
        Git("commit", "-m", message);
    }

    private string Git(params string[] args) => GitFixture.Run(root, args);
}
