using Atlas.Adapters.Trx;
using Atlas.Portable;

namespace Atlas.Adapters.Tests;

public sealed class TrxTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("atlas-trx-").FullName;
    private string Queue => Path.Join(root, ".atlas", ".pending");
    private string Report => Path.Join(root, "private-name.trx");
    private TrxAdapter Adapter => new(root);

    public void Dispose() => Directory.Delete(root, true);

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
        Assert.Equal(test, Adapter.Observe("t1", Report));
        Assert.Equal(test, Adapter.Observe("t1", Report));
        File.WriteAllText(Report, trx.Replace("passed=\"3\"", "passed=\"2\""));
        Assert.Throws<InvalidDataException>(() => Adapter.Observe("t1", Report));
        Assert.Equal(test, Assert.Single(new Events(root).Pending()));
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
        Assert.Equal(new Signal("typed", "test", 1, 0, expected), Adapter.Observe("typed", Report));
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
        var error = Assert.Throws<InvalidDataException>(() => Adapter.Observe("t1", Report));
        Assert.DoesNotContain("private", error.Message);
        Assert.Empty(new Events(root).Pending());
    }
}
