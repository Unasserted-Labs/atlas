using System.Text.Json;
using Atlas.Api.Continuity;
using Atlas.Portable;

namespace Atlas.Api.Tests;

public sealed class CompositionTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => AtlasFactory.RemoveFixture(root);

    private static readonly KnowledgeChange Rule = new("Privacy", "decision", "Keep workspace state",
        Decision: "frame.profile", Outcome: "persist", When: new() { ["os"] = ["macos", "windows"] });
    private readonly GitState git = new(null, null, null);

    private (KnowledgeRepository Repository, string Head) Create(string folder, params KnowledgeChange[] changes)
    {
        var target = Directory.CreateDirectory(Path.Join(root, folder)).FullName;
        var repo = new KnowledgeRepository(Path.Join(root, "connections", folder), folder, target);
        var head = repo.Save("owner", git, new("empty", "first", Changes: changes)).Head;
        return (repo, head);
    }

    private JsonElement Read(KnowledgeRepository repository, string head, string operation, KnowledgeQuery query)
    {
        var project = new Project("demo", "Desktop", repository.RepositoryPath, false, DateTime.UtcNow);
        var page = repository.AgentPage(head, project, git, operation, query);
        var result = JsonSerializer.SerializeToElement(page, JsonSerializerOptions.Web);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(result.GetRawText()) <= query.Budget * 3);
        return result;
    }

    [Fact]
    public void Match_case_insensitively_and_consolidate_equal_sets_without_deleting_evidence()
    {
        var (repo, head) = Create("main", Rule, Rule with
        {
            Decision = "FRAME.PROFILE", Outcome = "PERSIST", When = new() { ["OS"] = ["WINDOWS", "MACOS"] }
        });
        var facts = new Dictionary<string, string> { ["OS"] = "MacOS" };
        var brief = Read(repo, head, "context", new(Task: "workspace", Facts: facts));
        Assert.Single(brief.GetProperty("records").EnumerateArray());
        var evidence = Read(repo, head, "inspect", new(Specialist: "Privacy", Facts: facts));
        Assert.Equal(2, evidence.GetProperty("records").GetArrayLength());
    }

    [Fact]
    public void Preserve_legacy_labels_and_resolve_each_hierarchy_independently()
    {
        var (repo, head) = Create("main", Rule, new("Legacy@X#1", "decision", "A contribution"));
        var (other, _) = Create("donor", new("Parent", "decision", "Consult"),
            new("Privacy", "decision", "Child", Parent: "Parent"));
        var pin = ProjectContinuityTests.CommitAtlas(other.RepositoryPath);
        new Store(repo.RepositoryPath).AddDependency("team", other.RepositoryPath, pin);
        head = repo.Head();
        var legacy = Read(repo, head, "inspect", new(Specialist: "Legacy@X#1"));
        Assert.Single(legacy.GetProperty("records").EnumerateArray());
        var page = Read(repo, head, "inspect", new(Specialist: "Privacy", ParentDepth: 1));
        var row = Assert.Single(page.GetProperty("records").EnumerateArray());
        Assert.Equal("Parent", row.GetProperty("specialist").GetString());
        Assert.StartsWith($"team@{pin}#", row.GetProperty("id").GetString());
    }

    [Fact]
    public void Composition_is_bound_to_the_operation_query_and_facts_even_for_local_only_views()
    {
        var (repo, head) = Create("main", Rule, Rule with { Text = "Keep temporary workspace state" });
        var q = new KnowledgeQuery(Query: "workspace", Limit: 1, Facts: new() { ["os"] = "macos" });
        var page = Read(repo, head, "search", q);
        var next = q with { Offset = page.GetProperty("nextOffset").GetInt32() };
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "search", next));
        next = next with { Composition = page.GetProperty("composition").GetString() };
        Assert.Single(Read(repo, head, "search", next).GetProperty("records").EnumerateArray());
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "search", next with { Kind = "procedure" }));
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "search", next with { Query = "temporary" }));
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "context", next with { Task = "workspace" }));
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "search", next with { Facts = null }));
    }

    [Fact]
    public void Proposed_decision_outside_the_search_page_withholds_only_the_disputed_advice()
    {
        var (repo, head) = Create("main", Rule);
        var alternative = Rule with { Text = "Isolate profiles", Outcome = "isolate", When = new() { ["os"] = ["windows"] } };
        var draft = repo.Save("agent", git, new(head, "proposal", Changes: [alternative]));
        var query = new KnowledgeQuery(Task: "workspace", Facts: new() { ["os"] = "windows" }, Limit: 1);
        var row = Assert.Single(Read(repo, draft.Head, "context", query).GetProperty("records").EnumerateArray());
        Assert.Equal("proposed", row.GetProperty("reviewStatus").GetString());
        Assert.False(row.GetProperty("active").GetBoolean());
        Assert.DoesNotContain(Rule.Text, row.GetRawText());
        Assert.DoesNotContain(alternative.Text, row.GetRawText());
        var other = query with { Facts = new() { ["os"] = "macos" } };
        Assert.Contains(Rule.Text, Read(repo, draft.Head, "context", other).GetRawText());
    }

    [Fact]
    public void Malformed_conditions_cannot_overwrite_valid_working_files()
    {
        var (repo, head) = Create("main", new KnowledgeChange("Privacy", "decision", "Legacy"));
        KnowledgeChange[] invalid = [
            Rule with { Decision = null }, Rule with { Outcome = null }, Rule with { Kind = "question" },
            Rule with { When = new() { ["os"] = ["macOS", "macos"] } },
            Rule with { When = new() { ["os"] = ["macOS"], ["OS"] = ["Windows"] } },
            Rule with { When = new() { ["os"] = [] } }, Rule with { When = new() { ["os"] = [null!] } },
            Rule with { When = new() { ["os"] = null! } }, Rule with { Origin = "two\nlines" }
        ];
        foreach (var item in invalid)
            Assert.Throws<AtlasProblem>(() => repo.Save("owner", git, new(head, "invalid", Changes: [item])));
        Assert.Equal(head, repo.Head());
        Assert.Throws<AtlasProblem>(() => Read(repo, head, "context",
            new(Facts: new() { ["os"] = "macos", ["Os"] = "windows" })));
    }

    [Fact]
    public void Corrections_cannot_silently_lose_conditions_or_leave_obsolete_conflicts()
    {
        var (repo, head) = Create("main", Rule);
        var revision = ProjectContinuityTests.CommitAtlas(repo.RepositoryPath);
        var prior = Read(repo, head, "inspect", new(Specialist: Rule.Specialist)).GetProperty("records")[0];
        var changed = Rule with { Kind = "correction", Outcome = "isolate", Text = "Use separate profiles",
            Supersedes = prior.GetProperty("id").GetString() };
        Assert.Throws<AtlasProblem>(() => repo.Save("owner", git,
            new(head, "correct", Changes: [changed with { When = null }])));
        Assert.Throws<AtlasProblem>(() => repo.Save("owner", git,
            new(head, "correct", Changes: [changed with { Decision = null, Outcome = null }])));
        var updated = repo.Save("owner", git, new(head, "correct", Changes: [changed]));
        var query = new KnowledgeQuery(Task: "workspace", Facts: new() { ["os"] = "macos" });
        var result = Read(repo, updated.Head, "context", query);
        var row = Assert.Single(result.GetProperty("records").EnumerateArray());
        Assert.Equal("isolate", row.GetProperty("outcome").GetString());
        Assert.Equal("applicable", row.GetProperty("status").GetString());
        Assert.Equal("persist", Read(repo, revision, "context", query).GetProperty("records")[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public void An_unresolved_direct_match_stays_ahead_of_incidental_platform_advice()
    {
        var (repo, head) = Create("tray",
            new("Tray", "decision", "Choose the native tray flyout for commands.",
                Decision: "tray.surface", Outcome: "native", When: new() { ["content"] = ["commands"] }),
            new("Runtime", "decision", "Package the tray helper in the application bundle.",
                Decision: "desktop.runtime", Outcome: "appkit", When: new() { ["os"] = ["macos"] }));
        var page = Read(repo, head, "context",
            new(Task: "Which tray flyout?", Facts: new() { ["os"] = "macos" }, Limit: 1));
        var row = Assert.Single(page.GetProperty("records").EnumerateArray());
        Assert.Equal("needsFacts", row.GetProperty("status").GetString());
        Assert.Equal("content", row.GetProperty("missingFacts")[0].GetString());
    }

    [Fact]
    public void A_small_budget_keeps_the_warning_and_a_recoverable_qualified_id()
    {
        var (repo, head) = Create("main", Rule with { Text = "Clear data", Outcome = "clear" });
        var (donor, _) = Create("other", Rule with { Limitations = new string('x', 900) });
        var pin = ProjectContinuityTests.CommitAtlas(donor.RepositoryPath);
        new Store(repo.RepositoryPath).AddDependency("team", donor.RepositoryPath, pin);
        head = repo.Head();
        var facts = new Dictionary<string, string> { ["os"] = "macos" };
        var page = Read(repo, head, "context", new(Task: "workspace", Facts: facts, Budget: 256));
        var row = page.GetProperty("records")[0];
        Assert.Equal("conflict", row.GetProperty("status").GetString());
        Assert.True(row.GetProperty("truncated").GetBoolean());
        var q = new KnowledgeQuery(Id: row.GetProperty("id").GetString(), Facts: facts, Budget: 256);
        var full = "";
        while (true)
        {
            var fragment = Read(repo, head, "inspect", q);
            full += fragment.GetProperty("fragment").GetString();
            if (fragment.GetProperty("nextPart").ValueKind == JsonValueKind.Null) break;
            var part = fragment.GetProperty("nextPart").GetInt32();
            Assert.True(part > q.Part);
            q = q with { Composition = fragment.GetProperty("composition").GetString(), Part = part };
        }
        var record = JsonSerializer.Deserialize<KnowledgeRecord>(full, JsonSerializerOptions.Web)!;
        Assert.Equal(q.Id, record.Id);
        Assert.Equal("conflict", record.Status);
    }
}
