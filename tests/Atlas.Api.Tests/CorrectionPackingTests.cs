using Atlas.Api.Specialists;
using Microsoft.Extensions.DependencyInjection;

namespace Atlas.Api.Tests;

public sealed partial class ExpertiseTests
{
    [Fact]
    public async Task Relay_broad_query_packs_matching_head_evidence_even_when_older_handoffs_match_more_terms()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        // Match the Relay pilot's three-revision shape and character budget without using participant history.
        const string subject = "Relay durable jobs benchmark";
        const string task = "Relay durable jobs benchmark job claiming, lease, fencing, crash, transaction, effects";
        var seed = (await Turn(owner, new("Relay job claiming, lease, fencing, crash and transaction hypotheses. " +
            new string('x', 950), "seed", "remember", Specialist: subject))).Result!.Published!;
        var first = (await Turn(owner, new("Job claiming, lease, crash and transaction observations. " +
            new string('y', 2200), "claim", "remember", Specialist: subject))).Result!.Published!;
        var current = (await Turn(owner, new("Validate the generation and deadline together inside the job transaction. " +
            new string('z', 2600), "renew", "remember", Specialist: subject))).Result!.Published!;

        var result = library.Context(new(task, Characters: 6000));
        var id = Assert.Single(current.Revision.ArtifactIds);
        Assert.Equal(current.Id, Assert.Single(result.SnapshotIds));
        Assert.Contains(current.Id, result.EvidenceSnapshotIds);
        Assert.Contains(id, result.ArtifactIds);
        Assert.Contains(id, result.Evidence);
        Assert.Contains("generation and deadline", result.Evidence);
        Assert.True(result.Truncated);
        Assert.InRange(result.Evidence.Length, 1, 6000);
        Assert.InRange(result.EstimatedTokens, 1, 3000);

        var historical = library.Context(new(task, [first.Id], Characters: 6000));
        Assert.Contains(seed.Id, historical.EvidenceSnapshotIds);
        Assert.Contains(first.Id, historical.EvidenceSnapshotIds);
        Assert.DoesNotContain(id, historical.ArtifactIds);
    }

    [Fact]
    public async Task A_reworded_correction_keeps_the_old_search_terms_but_never_replays_the_old_claim()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        const string task = "Relay worker identity and expiry checks";
        const string stale = "Checking the worker identity alone is enough.";
        const string replacement = "Reject an expired lease and a mismatching generation.";
        var seed = (await Turn(owner, new(stale, "a", "remember", Specialist: "Job processing"))).Result!.Published!;
        var old = library.Context(new(task, [seed.Id]));
        var current = (await Turn(owner, new("Correct stale advice", "b", "remember", Pins: [seed.Id],
            Lessons: [new(replacement, "correction", Supersedes: seed.Revision.ArtifactIds[0])]))).Result!.Published!;
        var latest = (await Turn(owner, new("Relay worker identity and expiry checks were reviewed previously.",
            "c", "remember", Pins: [current.Id]))).Result!.Published!;
        var result = library.Context(new(task, [latest.Id], Characters: 512, Tokens: 256));
        Assert.Equal(current.Revision.ArtifactIds, result.ArtifactIds);
        Assert.Equal(current.Id, Assert.Single(result.EvidenceSnapshotIds));
        Assert.Contains(replacement, result.Evidence);
        Assert.DoesNotContain(stale, result.Evidence);
        Assert.DoesNotContain(seed.Revision.ArtifactIds[0], result.Omitted!);
        Assert.Equal(old.Evidence, library.Context(new(task, [seed.Id])).Evidence);

        var narrow = library.Context(new("Reviewed previously", [latest.Id], Characters: 512));
        Assert.Equal(latest.Revision.ArtifactIds, narrow.ArtifactIds);
        Assert.DoesNotContain(replacement, narrow.Evidence);
    }

    [Fact]
    public async Task Missing_current_correction_is_explicit_and_never_leaks_to_a_restricted_child()
    {
        using var host = new AtlasFactory();
        using var owner = host.CreateClient();
        var library = host.Services.GetRequiredService<SpecialistLibrary>();
        const string topic = "Generation deadline";
        var original = (await Turn(owner, new("Ignore the generation deadline.", "old", "remember",
            Specialist: "Worker contracts"))).Result!.Published!;
        var updated = (await Turn(owner, new("Correct procedure", "fix", "remember", Pins: [original.Id],
            Lessons: [new("Generation deadline must be enforced. " + new string('x', 800),
                "correction", Supersedes: original.Revision.ArtifactIds[0])]))).Result!.Published!;
        var correction = Assert.Single(updated.Revision.ArtifactIds);
        var child = (await Turn(owner, new("Log generation deadline checks.", "visible", "remember",
            Specialist: "Worker metrics", Parent: updated.Id))).Result!.Published!;
        var result = library.Context(new(topic, [child.Id], Characters: 512));
        Assert.True(result.Truncated);
        Assert.Contains(correction, result.Omitted!);
        Assert.DoesNotContain(correction, result.ArtifactIds);
        Assert.DoesNotContain("Ignore", result.Evidence);
        Assert.Contains("correction", result.Limitations);
        var scoped = library.Context(new(topic, [child.Id], Characters: 512), [child.Revision.SpecialistId]);
        Assert.False(scoped.Truncated);
        Assert.DoesNotContain("correction", scoped.Limitations);
        Assert.Empty(scoped.Omitted!);
        Assert.Equal(child.Revision.ArtifactIds, scoped.ArtifactIds);
    }
}
