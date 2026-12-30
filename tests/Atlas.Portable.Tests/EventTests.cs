using System.Diagnostics;

namespace Atlas.Portable.Tests;

public sealed class EventTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-events-").FullName;
    private string Queue => Path.Join(root, ".atlas", ".pending");
    private string Report => Path.Join(root, "private-name.trx");
    private Events Events => new(root);

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void Reminders_require_initialization_are_local_and_deduplicate_by_id()
    {
        Assert.Throws<InvalidDataException>(() => Events.Observe("review", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        new Store(root).Init();
        Assert.Empty(Events.Pending());
        Assert.False(Directory.Exists(Queue));
        var review = Events.Observe("review", "b");
        var conversation = Events.Observe("conversation", "a");
        Assert.Equal(review, Events.Observe("review", "b"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "b"));
        Assert.Equal([conversation, review], Events.Pending());
        Events.Acknowledge("b");
        Events.Acknowledge("b");
        Assert.Equal(conversation, Assert.Single(Events.Pending()));
        Assert.Empty(new Store(root).ReadAll());
    }

    [Fact]
    public void Trx_retains_only_counters_and_rejects_changed_results_under_the_same_id()
    {
        new Store(root).Init();
        const string trx = """
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results><UnitTestResult testName="private" outcome="Failed">
                <Output><StdOut>password=private</StdOut></Output>
              </UnitTestResult></Results>
              <ResultSummary outcome="Failed">
                <Counters total="6" passed="3" failed="1" notExecuted="2"/>
              </ResultSummary>
            </TestRun>
            """;
        File.WriteAllText(Report, trx);
        var test = new Signal("t1", "test", 3, 1, 2);
        Assert.Equal(test, Events.Tests("t1", Report));
        Assert.Equal(test, Events.Tests("t1", Report));
        File.WriteAllText(Report, trx.Replace("passed=\"3\"", "passed=\"2\""));
        Assert.Throws<InvalidDataException>(() => Events.Tests("t1", Report));
        Assert.Equal(test, Assert.Single(Events.Pending()));
        foreach (var path in Directory.GetFiles(Queue))
        {
            Assert.DoesNotContain("private", path);
            Assert.DoesNotContain("private", File.ReadAllText(path));
        }
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    public void Trx_counts_explicit_xunit_skips_without_double_counting(int reported, int expected)
    {
        new Store(root).Init();
        File.WriteAllText(Report, $"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult outcome="Passed"><InnerResults>
                  <UnitTestResult outcome="NotExecuted"/>
                </InnerResults></UnitTestResult>
                <UnitTestResult outcome="NotExecuted"/>
                <UnitTestResult outcome="NotExecuted"/>
              </Results>
              <ResultSummary><Counters passed="1" failed="0" notExecuted="{reported}"/></ResultSummary>
            </TestRun>
            """);
        Assert.Equal(new Signal("typed", "test", 1, 0, expected), Events.Tests("typed", Report));
    }

    [Theory]
    [InlineData("<!DOCTYPE TestRun SYSTEM 'file:///private'><TestRun/>")]
    [InlineData("<TestRun><ResultSummary><Counters passed='-2' failed='1' notExecuted='0'/></ResultSummary></TestRun>")]
    [InlineData("<TestRun><Results><Counters passed='1' failed='1' notExecuted='0'/></Results></TestRun>")]
    [InlineData("<TestRun><ResultSummary><Counters passed='1' failed='1' notExecuted='0'/></ResultSummary><private>")]
    public void Invalid_reports_fail_without_leaking_or_enqueuing(string input)
    {
        new Store(root).Init();
        File.WriteAllText(Report, input);
        var error = Assert.Throws<InvalidDataException>(() => Events.Tests("t1", Report));
        Assert.DoesNotContain("private", error.Message);
        Assert.Empty(Events.Pending());
    }

    [Fact]
    public void Unrelated_files_and_invalid_ids_are_never_overwritten_or_acknowledged()
    {
        new Store(root).Init();
        Assert.Throws<InvalidDataException>(() => Events.Observe("invalid", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "../atlas"));
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("../atlas"));
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "ghp_123456789012"));
        Assert.False(Directory.Exists(Queue));
        Directory.CreateDirectory(Queue);
        var ignore = Path.Join(Queue, ".gitignore");
        File.WriteAllText(ignore, "!*");
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Equal("!*", File.ReadAllText(ignore));
        File.Delete(ignore);
        var path = Path.Join(Queue, "a.json");
        const string other = """{"id":"b","kind":"edit"}""";
        File.WriteAllText(path, other);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Assert.Equal(other, File.ReadAllText(path));
    }

    [Fact]
    public void Links_cannot_redirect_reminders_or_acknowledgements()
    {
        if (OperatingSystem.IsWindows()) return;
        new Store(root).Init();
        Directory.CreateSymbolicLink(Queue, root);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Directory.Delete(Queue);
        Directory.CreateDirectory(Queue);
        File.CreateSymbolicLink(Path.Join(Queue, "a.json"), Report);
        Assert.Throws<InvalidDataException>(() => Events.Observe("edit", "a"));
        Assert.Throws<InvalidDataException>(() => Events.Pending());
        Assert.Throws<InvalidDataException>(() => Events.Acknowledge("a"));
        Assert.False(File.Exists(Report));
    }

    [Fact]
    public void Commit_uses_only_head_and_git_ignores_pending_files()
    {
        new Store(root).Init();
        Git("init", "--template=");
        Git("commit", "--allow-empty", "-m", "private title");
        var signal = new Signal(Git("rev-parse", "--verify", "HEAD"), "commit");
        Assert.Equal(signal, Events.Commit());
        Assert.Equal(signal, Events.Commit());
        Assert.Equal(signal, Assert.Single(Events.Pending()));
        Assert.Empty(Git("ls-files", "--others", "--exclude-standard", "--", ".atlas/.pending"));
        Assert.DoesNotContain("private", File.ReadAllText(Path.Join(Queue, signal.Id + ".json")));
    }

    private string Git(params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GIT_")).ToArray())
            start.Environment.Remove(key);
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        foreach (var arg in new[] { "-c", "user.name=Tests", "-c", "user.email=test@example.org" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return text.Trim();
    }
}
