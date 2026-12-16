using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistLibrary
{
    private readonly Dictionary<string, string> progress = [];

    private Execution ToExecution(SpecialistRun run)
    {
        var plan = run.Plan;
        Result? result = run.Status == "completed" ? new(run.Answer ?? "",
            run.Publication is null ? null : Resolve(run.Publication.SnapshotId, plan.Readable), run.Usage,
            run.Changes?.Select(c => Resolve(c.SnapshotId, plan.Readable)).ToArray()) : null;
        return new(run.Id, run.SessionId, run.Actor, run.CreatedAt, run.Status, plan, result, run.Error,
            progress.GetValueOrDefault(run.Id), run.Context, run.Knowledge, run.Usage, run.OfferResearch);
    }

    private SpecialistRun Require(string id, string actor = "owner")
    {
        var run = store.FindRun(id);
        if (run is null || (actor != "owner" && run.Actor != actor)) throw AtlasProblem.NotFound("Execution");
        return run;
    }

    public Execution Status(string id, string actor = "owner")
    {
        lock (Gate) return ToExecution(Require(id, actor));
    }

    public object Activity(int offset)
    {
        lock (Gate) return store.Runs().OrderByDescending(r => r.CreatedAt).Skip(Math.Max(0, offset)).Take(50)
            .Select(r => new { r.Id, r.SessionId, r.Actor, Created = r.CreatedAt,
                r.Status, Text = Clip(r.Plan.Text, 100), r.Plan.Mode, r.Plan.Decision, Changed = r.Changes?.Length, r.Usage, r.Knowledge, SnapshotId = r.Publication?.SnapshotId, r.Error }).ToArray();
    }

    public Execution[] Session(string session, int offset = 0, int limit = 20)
    {
        lock (Gate) return store.Runs().Where(t => t.SessionId == session).OrderByDescending(t => t.CreatedAt)
            .Skip(Math.Max(0, offset)).Take(Math.Clamp(limit, 1, 20)).Reverse().Select(ToExecution).ToArray();
    }

    internal (Execution Turn, bool Dispatch) Accept(TurnRequest request, string actor, EngineInfo info, string[]? scope, string? destination)
    {
        lock (Gate)
        {
            var id = SpecialistStore.RunId(actor, Required(request.IdempotencyKey, 128));
            var fingerprint = Hash(Encode(request));
            if (store.FindRun(id) is { } saved)
            {
                if (saved.Fingerprint != fingerprint) throw AtlasProblem.Conflict("Use this idempotency key only for an exact retry.");
                return (ToExecution(saved), false);
            }

            var session = request.SessionId ?? Guid.NewGuid().ToString();
            Execution? prior = null;
            if (request.SessionId is not null)
            {
                prior = Session(session, limit: 1).SingleOrDefault();
                if (prior?.Actor != actor) throw AtlasProblem.NotFound("Session");
                if (prior.Status is "queued" or "running") throw AtlasProblem.Conflict("Wait for the active turn or cancel it.");
            }
            var plan = Prepare(request, prior, info, scope, destination);
            if (plan.Mode != "remember" && store.Runs().Count(t => t.Status is "running" or "queued") >= 32)
                throw AtlasProblem.Conflict("Atlas is busy. Retry the same request later.");
            var run = new SpecialistRun(id, actor, fingerprint, session, DateTime.UtcNow, "queued", plan);
            if (plan.Mode != "remember")
            {
                store.SaveRun(run);
                return (ToExecution(run), true);
            }
            var added = new Contribution(actor == "owner" ? "user report" : "external report", plan.Text,
                plan.Provenance ?? "Reported in chat", plan.Limitations ?? "Self-reported. Not independently verified.", [], []);
            // Persist a reservation so a crash after manifest replacement can recover this exact batch.
            store.SaveRun(run);
            SpecialistRun completed;
            try { completed = Finish(run, "Recorded as an unverified report.", added, null); }
            catch
            {
                store.SaveRun(store.RecoverPublication(run) ?? run with { Status = "failed", Error = "Report validation or publication failed." });
                throw;
            }
            return (ToExecution(completed), false);
        }
    }

    internal bool Start(string id)
    {
        lock (Gate)
        {
            var run = Require(id);
            if (run.Status != "queued") return false;
            if (run.Plan.Mode == "learn") store.RequireLearning();
            store.SaveRun(run with { Status = "running" });
            return true;
        }
    }

    internal void Report(string id, string text)
    {
        Check(text);
        lock (Gate) progress[id] = Clip(text, 12000);
    }

    internal void ReportUsage(string id, ResearchUsage usage)
    {
        lock (Gate) store.SaveRun(Require(id) with { Usage = usage });
    }

    internal Execution End(string id, string status, string? error, string actor = "owner")
    {
        lock (Gate)
        {
            var run = Require(id, actor);
            progress.Remove(id);
            if (run.Status is "queued" or "running")
                store.SaveRun(store.RecoverPublication(run) ?? run with { Status = status, Error = error });
            return Status(id);
        }
    }

    internal void Complete(string id, string answer, Contribution? added, ResearchUsage? usage, bool offerResearch, CancellationToken ct)
    {
        lock (Gate)
        {
            ct.ThrowIfCancellationRequested();
            var run = Require(id);
            progress.Remove(id);
            if (run.Status != "running") return;
            // A semantic suggestion from the ordinary chat response can never spend another call.
            var offer = offerResearch && run.Actor == "owner" && run.Plan.Automatic && run.Plan.Mode == "ask"
                && run.Plan.Pins.Length == 0 && store.Policy.Enabled;
            Finish(run with { OfferResearch = offer }, answer, added, usage);
        }
    }

    private SpecialistRun Finish(SpecialistRun run, string answer, Contribution? added, ResearchUsage? usage)
    {
        Check(answer);
        var plan = run.Plan;
        var deltas = added is null ? [] : Curate(run, added);
        var items = deltas.SelectMany(d => d.Items).ToArray();
        var considered = run.Plan.Mode == "remember" ? run.Plan.Lessons?.Length ?? 1 : added?.Findings.Length ?? 0;
        var knowledge = run.Plan.Mode == "ask" ? null : new ChangeSummary(
            items.Count(i => i.Record?.Supersedes is null),
            items.Count(i => i.Record?.Change == "support"),
            items.Count(i => i.Record?.Change == "refine"),
            items.Count(i => i.Record?.Supersedes is not null && i.Record.Change is not ("support" or "refine")),
            Math.Max(0, considered - items.Length));
        Publication[] published = deltas.Length == 0 ? [] : store.PublishMany("learn:" + run.Id,
            run.Actor, run.Fingerprint, deltas, run.Actor == "owner" ? null : plan.TargetId ?? throw AtlasProblem.Conflict("Missing specialist destination."), knowledge);
        if (published.Length == 0 && added is not null)
            answer = (run.Plan.Mode == "learn" ? answer + "\n\n" : "") + "No distinct reusable lesson was saved.";
        var finished = run with { Status = "completed", Answer = answer, Publication = published.FirstOrDefault(),
            Changes = published, Usage = usage ?? run.Usage, Knowledge = knowledge };
        store.SaveRun(finished);
        return finished;
    }

    internal (Package Context, ChatTurn[] History, string SelectedRoots) Inputs(Execution run, int budget)
    {
        lock (Gate)
        {
            var plan = run.Plan;
            var history = Recent(run.SessionId, Math.Min(4000, budget / 3), plan.Text);
            var limit = Math.Min(plan.Mode == "learn" ? 6000 : 4500, budget / 3);
            var package = Build(plan.ResolvedTask ?? plan.Text, plan.Basis, plan.Readable,
                Math.Min(3000, limit), expansion: Math.Max(0, limit - 3000));
            var context = new ContextDiagnostics(history.Tokens, history.Excerpted, history.Omitted,
                package.EstimatedTokens, package.EvidenceSnapshotIds, package.ArtifactIds, package.AdditionalRecords,
                package.OmittedCount, package.Omitted ?? [], package.TraversalLimited);
            store.SaveRun(Require(run.Id) with { Context = context });
            // Use snapshot-local labels even after a rename. Older records in the
            // package may come from a different revision than the permitted root.
            var roots = plan.Basis.Select(id =>
            {
                var revision = store.Snapshot(id, plan.Readable).Snapshot;
                return new { id, revision.Name, version = revision.Revision };
            });
            return (package, history.Turns, Encode(roots));
        }
    }
}
