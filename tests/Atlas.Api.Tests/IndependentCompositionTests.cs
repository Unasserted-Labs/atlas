using System.Net;
using System.Net.Http.Json;
using Atlas.Api.Continuity;

namespace Atlas.Api.Tests;

public sealed partial class ProjectContinuityTests
{
    // The owner publishes an ordinary checkpoint. Read it back through the authenticated agent listener.
    private async Task<(string Pin, string Route)> AttachFixture(
        HttpClient owner, ProjectSetup checkout, string alias, params object[] changes)
    {
        var author = await Bind(owner, "upstream-" + alias);
        var path = "/api/projects/" + author.Project.Id;
        var save = await KnowledgeCall(owner, path + "/checkpoint",
            new { expectedHead = "empty", retryKey = "initial", changes });
        var pin = save.GetProperty("head").GetString()!;
        var clonePath = (await KnowledgeCall(owner, path + "/open", new { })).GetProperty("repositoryPath").GetString();
        var route = $"/api/projects/{checkout.Project.Id}/attachments";
        await KnowledgeCall(owner, route, new { alias, clonePath, pin });
        return (pin, route);
    }

    [Fact]
    public async Task Composition_checks_scope_even_when_a_distractor_wins_on_lexical_overlap()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var checkout = await Bind(owner, "reader");
        using var agent = Adapter(checkout);
        const string task = "tray flyout";
        await AttachFixture(owner, checkout, "frame",
            new { specialist = "Tray", kind = "decision", decision = "tray.surface", outcome = "native",
                text = "Native tray flyout before browser startup.", basis = "FRAME README", check = "Cold launch",
                when = new { platform = new[] { "windows", "macos" }, content = new[] { "actions" } } },
            new { specialist = "Tray", kind = "decision", decision = "tray.surface", outcome = "web",
                text = "HTML tray flyout. Use the web tray flyout for HTML tray flyout content.",
                basis = "FRAME README", check = "Render HTML", when = new { content = new[] { "html" } } });
        var known = await Page(agent, "context", new
            { task, facts = new { platform = "macos", content = "actions" }, budget = 1200 }, 1200);
        var native = Assert.Single(known.GetProperty("records").EnumerateArray());
        Assert.Equal("native", native.GetProperty("outcome").GetString());
        Assert.Equal("applicable", native.GetProperty("status").GetString());
        var id = native.GetProperty("id").GetString();
        Assert.StartsWith("frame@", id);
        var inspection = await Page(agent, "inspect", new
            { id, facts = new { platform = "linux", content = "actions" }, budget = 1200 }, 1200);
        Assert.Equal("excluded", Assert.Single(inspection.GetProperty("records").EnumerateArray()).GetProperty("status").GetString());

        var absent = await Page(agent, "context", new
            { task, facts = new { platform = "linux", content = "actions" }, budget = 1200 }, 1200);
        Assert.Empty(absent.GetProperty("records").EnumerateArray());

        var incomplete = await Page(agent, "context", new
            { task, facts = new { content = "actions" }, budget = 1200 }, 1200);
        var question = Assert.Single(incomplete.GetProperty("records").EnumerateArray());
        Assert.Equal("needsFacts", question.GetProperty("status").GetString());
        Assert.Equal("platform", Assert.Single(question.GetProperty("missingFacts").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task Composition_cannot_hide_a_conflict_behind_a_nonmatching_term_or_one_record_limit()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var checkout = await Bind(owner, "editor");
        using var agent = Adapter(checkout);
        await AttachFixture(owner, checkout, "frame",
            new { specialist = "Owner", kind = "decision", decision = "session.exit", outcome = "orderly",
                text = "Use RequestQuitAsync.", basis = "docs/closing.md", check = "Veto and observe session.",
                when = new { action = new[] { "quit" } } });
        // Synthetic client conflict. No lexical overlap with the requested API name.
        var policy = await AttachFixture(owner, checkout, "team",
            new { specialist = "Owner", kind = "requirement", decision = "session.exit", outcome = "forced",
                text = "Dispose the owner.", basis = "Team policy", check = "Watch the renderer.",
                when = new { action = new[] { "quit" } } });
        var request = new { task = "RequestQuitAsync", facts = new { action = "quit" }, limit = 1, budget = 900 };
        var view = await Page(agent, "context", request, 900);
        Assert.Equal("empty", view.GetProperty("head").GetString());
        Assert.Equal("conflict", Assert.Single(view.GetProperty("records").EnumerateArray()).GetProperty("status").GetString());
        var composition = view.GetProperty("composition").GetString();
        Assert.False(string.IsNullOrWhiteSpace(composition));

        await KnowledgeCall(owner, policy.Route + "/remove", new { alias = "team", expectedPin = policy.Pin });
        using var stale = await agent.PostAsJsonAsync(Route + "context",
            new { request.task, request.facts, composition, offset = 1 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.DoesNotContain("Dispose the owner.", await stale.Content.ReadAsStringAsync());

        var current = await Page(agent, "context", request, 900);
        Assert.Equal("applicable", Assert.Single(current.GetProperty("records").EnumerateArray()).GetProperty("status").GetString());
        Assert.NotEqual(composition, current.GetProperty("composition").GetString());
    }

    [Fact]
    public async Task An_unresolved_local_exception_stops_advice_even_when_two_publishers_agree()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var checkout = await Bind(owner, "shared");
        using var agent = Adapter(checkout);
        const string task = "Persistent";
        var advice = new
        {
            specialist = "Storage", kind = "decision", decision = "profile", outcome = "persist",
            text = "Choose Persistent.", origin = "frame-readme", when = new { survive = new[] { "yes" } }
        };
        await AttachFixture(owner, checkout, "frame", advice);
        await AttachFixture(owner, checkout, "fork", advice);
        var policy = new
        {
            specialist = "Privacy", kind = "requirement", decision = "profile", outcome = "isolate",
            text = "Clear data on exit.", when = new { shared = new[] { "true" } }
        };
        await KnowledgeCall(owner, $"/api/projects/{checkout.Project.Id}/checkpoint",
            new { expectedHead = "empty", retryKey = "policy", changes = new[] { policy } });

        var first = await Page(agent, "context", new { task, facts = new { survive = "yes" }, budget = 1200 }, 1200);
        var results = first.GetProperty("records").EnumerateArray().ToArray();
        Assert.Equal(2, results.Length);
        Assert.All(results, record =>
        {
            Assert.Equal("needsFacts", record.GetProperty("status").GetString());
            Assert.Equal("shared", Assert.Single(record.GetProperty("missingFacts").EnumerateArray()).GetString());
        });
        Assert.DoesNotContain(advice.text, first.GetRawText());
        var facts = new { survive = "yes", shared = "false" };
        using var mixed = await agent.PostAsJsonAsync(Route + "context", new
        {
            task, facts, offset = 1, pin = first.GetProperty("head").GetString(),
            composition = first.GetProperty("composition").GetString()
        });
        Assert.Equal(HttpStatusCode.Conflict, mixed.StatusCode);
        var clarified = await Page(agent, "context", new { task, facts, budget = 1200 }, 1200);
        Assert.Equal(advice.text, Assert.Single(clarified.GetProperty("records").EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task Repeated_legacy_text_collapses_only_if_the_evidence_and_limitations_match()
    {
        using var host = new AtlasFactory(Data);
        using var owner = host.CreateClient();
        var checkout = await Bind(owner, "legacy");
        using var agent = Adapter(checkout);
        var legacy = new KnowledgeChange("Storage", "procedure", "Use Ephemeral.", Basis: "FRAME README");
        await AttachFixture(owner, checkout, "frame", legacy);
        await AttachFixture(owner, checkout, "fork", legacy, legacy with { Limitations = "Demo only" });
        var page = await Page(agent, "context", new { task = "Ephemeral", budget = 1200 }, 1200);
        var records = page.GetProperty("records").EnumerateArray().ToArray();
        Assert.Equal(2, records.Length);
        Assert.Contains(records, r => r.GetProperty("limitations").GetString() == "Demo only");
        Assert.All(records, r => Assert.Equal("unscoped", r.GetProperty("status").GetString()));
    }
}
