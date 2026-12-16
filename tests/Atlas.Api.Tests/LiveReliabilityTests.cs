using System.Net.Http.Json;
using Atlas.Api.Research;
using Atlas.Api.Specialists;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Atlas.Api.Tests;

public sealed partial class ExpertiseTests
{
    private static ResearchOutput Study(string subject, params EvidenceFinding[] findings) =>
        new("Synthetic research for regression testing.", [new("Controlled study", "https://example.org/a", "Synthetic only")],
            findings, new(20000, 800, 3)) { Subject = subject };

    private static EvidenceFinding Finding(string text, string action = "add", string? id = null, string kind = "procedure") =>
        new(text, [0], "medium") { Action = action, ArtifactId = id, Kind = kind };

    [Fact]
    public async Task Indirect_intent_can_offer_research_without_permission_to_dispatch_or_publish()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var calls = 0;
        host.Engine.ChatHandler = (_, _) => Task.FromResult(new ChatOutput("Check independent sources.", OfferResearch:true));
        host.Engine.ResearchHandler = (_, _) => { ++calls; return Task.FromResult(Study("Unexpected")); };
        var automatic = await Turn(owner, new("It would help to know what independent sources say about retention.", "auto"));
        Assert.True(automatic.OfferResearch);
        Assert.Null(automatic.Result!.Published);
        var selected = await Turn(owner, new("Research market retention", "explicit", "ask"));
        Assert.False(selected.OfferResearch);
        var saved = (await Turn(owner, new("Synthetic 2% churn", "record", "remember", Specialist:"Retention"))).Result!.Published!;
        Assert.False((await Turn(owner, new("Investigate churn", "old", Pins:[saved.Id]))).OfferResearch);
        (await owner.PostAsJsonAsync(Library + "/policy", new LearningPolicy(false))).EnsureSuccessStatusCode();
        Assert.False((await Turn(owner, new("Which sources cover retention?", "disabled"))).OfferResearch);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Repeat_investigations_consolidate_into_the_same_records_and_preserve_each_historical_version()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        const string domain = "Real-time computational matter simulation";
        const string subject = "Three-dimensional granular cellular automata";
        var output = Study(domain, Finding("Compare particle approaches and cellular automata for granular matter."));
        string? supplied = null;
        host.Engine.ResearchHandler = (input, _) => { supplied = input.Context; return Task.FromResult(output); };
        var investigation = await Turn(owner, new("Research computational matter simulation.", "general"));
        var general = investigation.Result!.Published!;
        const string original = "Alternate the block partition between ticks to avoid a fixed bias.";
        output = Study(subject, Finding(original), Finding("Resolve conflicts by assigning a winner.", kind: "decision"),
            Finding("Sleeping regions may miss boundary updates.", kind: "failure"), Finding("Validate mass conservation.")) with
            { InheritSnapshot = general.Id, RelatedSnapshot = general.Id };
        var first = await Turn(owner, new("Investigate three-dimensional granular cellular automata.", "deep",
            SessionId: investigation.SessionId));
        var v1 = first.Result!.Published!;
        Assert.Contains(general.Id, supplied);
        Assert.Equal(general.Id, v1.Revision.Parent);
        Assert.Equal([general.Id], v1.Revision.Basis);
        var catalog = library.Inspect(v1.Id).Specialist.Catalog!;
        Assert.Equal([general.Revision.SpecialistId], catalog.Related!);
        Assert.Null(catalog.ParentId);
        var records = v1.Revision.Records!;
        Assert.Equal(4, first.Knowledge!.Added);
        Assert.Equal("recommendation", records[1].Item.Kind);
        Assert.Equal("risk", records[2].Item.Kind);
        Assert.Equal(3, first.Usage!.SearchCalls);
        Assert.True(first.Context!.EvidenceTokens < first.Usage.InputTokens);

        output = Study("A different way of naming this investigation",
            Finding("Alternate block partition between ticks to avoid fixed bias!"),
            Finding("Arbitrate competing writes.", "unchanged", records[1].ArtifactId),
            Finding("Wake the inactive edges.", "unchanged", records[2].ArtifactId),
            Finding("Verify conservation of mass.", "unchanged", records[3].ArtifactId)) with { ReuseSnapshot = v1.Id };
        var repeated = await Turn(owner, new("Please investigate cellular automata again.", "repeat"));
        Assert.All(records, r => Assert.Contains(r.ArtifactId, supplied));
        Assert.Equal(4, repeated.Knowledge!.Unchanged);
        Assert.Null(repeated.Result!.Published);

        output = Study(subject, Finding("Shift partitions every tick.", "support", records[0].ArtifactId)) with
            { Sources = [new("Independent source", "https://example.org/b", "Synthetic only")] };
        var more = await Turn(owner, new("Investigate cellular automata again.", "support"));
        var v2 = more.Result!.Published!;
        var revision = Assert.Single(v2.Revision.Records!);
        Assert.Equal(1, more.Knowledge!.Supported);
        Assert.Equal(records[0].Item.Record!.Id, revision.Item.Record!.Id);
        Assert.Equal(records[0].ArtifactId, revision.Item.Record.Supersedes);
        Assert.Equal(original, revision.Item.Text);
        Assert.Equal(2, revision.Item.Sources.Length);
        output = output with { Findings = [Finding("Reworded support", "support", revision.ArtifactId)] };
        Assert.Null((await Turn(owner, new("Research cellular automata", "repeat-source"))).Result!.Published);

        output = Study(subject, Finding("Only alternate for synchronous ticks.", "refine", revision.ArtifactId),
            Finding("Resolve conflicts by rejecting both writes.", "supersede", records[1].ArtifactId));
        var correction = await Turn(owner, new("Research granular cellular automata.", "fix"));
        var v3 = correction.Result!.Published!;
        Assert.Equal(new ChangeSummary(0, 0, 1, 1, 0), correction.Knowledge);
        Assert.Equal(v2.Id, v3.Revision.Previous);
        Assert.Equal(general.Id, v3.Revision.Parent);
        var now = library.Context(new("Updates", [v3.Id]));
        Assert.Contains("Only alternate", now.Evidence);
        Assert.Contains("rejecting both", now.Evidence);
        Assert.DoesNotContain("assigning a winner", now.Evidence);
        Assert.DoesNotContain(original, now.Evidence);
        var then = library.Context(new("Updates", [v1.Id]));
        Assert.Contains(original, then.Evidence);
        Assert.Contains("assigning a winner", then.Evidence);
        Assert.DoesNotContain("rejecting both", then.Evidence);
        Assert.DoesNotContain("example.org/b", then.Evidence);
        Assert.Equal(2, library.Heads().Length);
        Assert.Equal(4, now.ArtifactIds.Intersect(records.Select(r => r.ArtifactId).Concat(v3.Revision.ArtifactIds)).Count());
        output = Study(subject, Finding(original));
        Assert.Null((await Turn(owner, new("Research cellular automata.", "stale"))).Result!.Published);
        output = Study(subject);
        var noChange = await Turn(owner, new("Research cellular automata.", "empty"));
        Assert.Null(noChange.Result!.Published);
        Assert.Equal(v3.Id, library.Inspect(v1.Id).Specialist.Current);
    }

    [Fact]
    public async Task Adaptive_context_reads_more_authorized_records_without_crossing_a_pin_or_suggesting_unavailable_tools()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var reports = Enumerable.Range(1, 32).Select(i => new Lesson($"Warranty obligation {i} applies to manufacturing defects.")).ToArray();
        foreach (var batch in reports.Chunk(16))
            await Turn(owner, new("Warranty schedule", batch[0].Text, "remember", Specialist:"Warranty terms", Lessons:batch));
        var pin = library.Heads().Single().Current;
        var future = await Turn(owner, new("Future coverage", "future", "remember", Pins:[pin]));
        var initial = library.Context(new("Warranty", [pin]));
        Assert.Equal(12, initial.ArtifactIds.Length);
        Assert.Equal(20, initial.OmittedCount);
        var read = await Turn(owner, new("Review warranty coverage", "ask", Pins:[pin]));
        var use = read.Context!;
        Assert.True(use.AdditionalRecords > 0);
        Assert.Equal(32, use.ArtifactIds.Length + use.OmittedCount);
        Assert.NotEmpty(use.Omitted);
        var prompt = host.Engine.LastChat!;
        Assert.DoesNotContain("inspect", prompt.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Future coverage", prompt.Context);
        Assert.All(use.ArtifactIds, id => Assert.Contains(id, prompt.Context));
        Assert.All(use.Omitted, id => Assert.DoesNotContain(id, prompt.Context));
        Assert.InRange(use.EvidenceTokens, 1, 4500);
        Assert.Equal(future.Result!.Published!.Id, library.Heads().Single().Current);
        Assert.Null(read.Knowledge);
        Assert.Equal(use.ArtifactIds, library.Status(read.Id).Context!.ArtifactIds);
    }

    [Fact]
    public async Task Unconsulted_lineage_and_cross_specialist_model_edits_cannot_publish()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        var manual = (await Turn(owner, new("Charge in local currency.", "human", "remember", Specialist:"Billing"))).Result!.Published!;
        var output = Study("Warehouse logistics", Finding("Track transit times.")) with { InheritSnapshot = manual.Id };
        host.Engine.ResearchHandler = (_, _) => Task.FromResult(output);
        async Task Rejected(string prompt, string key)
        {
            var run = (await (await owner.PostAsJsonAsync(Library + "/turns", new TurnRequest(prompt, key)))
                .Content.ReadFromJsonAsync<Execution>())!;
            for (var i = 0; i < 200 && run.Status is "running" or "queued"; ++i)
            {
                await Task.Delay(20);
                run = library.Status(run.Id);
            }
            Assert.Equal("failed", run.Status);
            Assert.Null(run.Result);
        }
        await Rejected("Research warehouse logistics.", "lineage");
        output = Study("Billing", Finding("Keep the original invoice."), Finding("Overwrite human evidence.", "supersede",
            manual.Revision.ArtifactIds[0]));
        await Rejected("Research billing.", "human-edit");
        Assert.Equal(manual.Id, library.Heads().Single().Current);
        output = Study("Billing", Finding("Check rounding before invoicing."));
        var bill = (await Turn(owner, new("Research billing.", "billing"))).Result!.Published!;
        output = Study("International taxation", Finding("Other rule.", "refine", bill.Revision.ArtifactIds[0]));
        await Rejected("Investigate international taxation for billing.", "cross");
        Assert.Equal(bill.Id, library.Heads().Single().Current);
    }
}
