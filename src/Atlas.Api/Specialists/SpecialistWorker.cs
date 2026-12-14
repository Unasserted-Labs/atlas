using System.Collections.Concurrent;
using System.Threading.Channels;
using Atlas.Api.Context;
using Atlas.Api.Integrations;
using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

public sealed class SpecialistWorker(SpecialistLibrary library, IResearchEngine engine, WorkRuntime runtime,
    Connections connections, IConfiguration configuration,
    ILogger<SpecialistWorker> logger) : BackgroundService
{
    private readonly Channel<Execution> queue = Channel.CreateBounded<Execution>(32);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> running = new();

    // Caller identity comes exclusively from the authenticated listener or the owner route.
    public Execution Submit(TurnRequest request, string actor = "owner", string[]? scope = null, string? destination = null)
    {
        var (turn, dispatch) = library.Accept(request, actor, engine.Info, scope, destination);
        if (dispatch && !queue.Writer.TryWrite(turn))
            return library.End(turn.Id, "failed", "Queue unavailable. No model call was made.");
        return turn;
    }

    public Execution Cancel(string id, string actor = "owner")
    {
        var turn = library.End(id, "cancelled", "Cancelled. Provider usage may have occurred.", actor);
        if (turn.Status == "cancelled" && running.TryGetValue(id, out var source))
        {
            try { source.Cancel(); } catch (ObjectDisposedException) { }
        }
        return turn;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(queue.Reader.ReadAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = stoppingToken }, RunAsync);

    private async ValueTask RunAsync(Execution turn, CancellationToken stopping)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        running[turn.Id] = source;
        try
        {
            await runtime.Executions.WaitAsync(source.Token);
            try
            {
                var plan = turn.Plan;
                source.CancelAfter(TimeSpan.FromSeconds(Math.Min(plan.Seconds, runtime.TimeoutSeconds)));
                if (!Authorized(turn, () => library.Start(turn.Id))) return;
                var (answer, added, usage, offerResearch) = await InvokeAsync(turn, source.Token);
                Authorized(turn, () =>
                {
                    library.Complete(turn.Id, answer, added, usage, offerResearch, source.Token);
                    return true;
                });
            }
            finally { runtime.Executions.Release(); }
        }
        catch (OperationCanceledException)
        {
            library.End(turn.Id, stopping.IsCancellationRequested ? "interrupted" : "cancelled",
                "Stopped or timed out. Check provider usage before starting another request.");
        }
        catch (Exception error)
        {
            logger.LogWarning("Specialist execution {Id} stopped with {Type}", turn.Id, error.GetType().Name);
            library.End(turn.Id, "failed", error switch
            {
                AtlasProblem { Status: 401 or 403 } => "Authorization unavailable. Check your connection and provider.",
                AtlasProblem { Status: 400 } => "Check context limits and remove any credentials from inputs or sources.",
                AtlasProblem { Status: 409 } => "Provider, permissions or ancestry changed. Review settings and the latest snapshot.",
                _ => "Could not complete or validate this result. Check provider settings and usage before retrying."
            });
        }
        finally { running.TryRemove(turn.Id, out _); }
    }

    private bool Authorized(Execution turn, Func<bool> action) =>
        turn.Actor == "owner" ? action() : connections.WithAccess(turn.Actor, turn.Plan.Mode, _ => action());

    // No provider read tools or delegation loop. Each authorization permits a single invocation.
    private async Task<(string Answer, Contribution? Added, ResearchUsage? Usage, bool OfferResearch)> InvokeAsync(Execution turn, CancellationToken ct)
    {
        var plan = turn.Plan;
        var info = engine.Info;
        if (!info.Configured || (info.Mode, info.Model) != (plan.Provider, plan.Model))
            throw AtlasProblem.Conflict("The configured provider changed.");
        var policy = new ContextPolicy(configuration, engine);
        var budget = Math.Min(policy.InputTokenBudget,
            (policy.ModelContextTokens ?? int.MaxValue) - policy.OutputReserveTokens);
        if (budget < 4096) throw AtlasProblem.Invalid("Insufficient model input allowance.");
        var (package, history, selectedRoots) = library.Inputs(turn, budget);
        var instructions = package.Guidance + " " + package.Limitations;
        Task Progress(ChatProgress update, CancellationToken token)
        {
            if (update is { Kind: "invocation", Usage: { } usage }) library.ReportUsage(turn.Id, usage);
            token.ThrowIfCancellationRequested();
            if (update.Kind is "activity" or "content" && update.Text is not null)
                library.Report(turn.Id, update.Text);
            return Task.CompletedTask;
        }
        if (plan.Mode == "ask")
        {
            var response = await engine.ChatAsync(new(plan.Text, instructions, package.Evidence, history)
            {
                Progress = Progress, ExpectedProvider = info,
                InputTokenBudget = budget, OutputReserveTokens = policy.OutputReserveTokens, ModelContextTokens = policy.ModelContextTokens
            }, ct);
            return (response.Content, null, response.Usage, response.OfferResearch);
        }

        var context = "Selected roots: " + selectedRoots + "\n" + package.Evidence + "\nRecent discussion for orientation only, unverified:\n" + Encode(history);
        var output = await engine.ResearchAsync(new(plan.Target ?? "", plan.Text, instructions, context)
        {
            ExplicitResearch = !plan.Automatic, InputTokenBudget = budget, OutputReserveTokens = policy.OutputReserveTokens,
            ModelContextTokens = policy.ModelContextTokens, ExpectedProvider = info, Progress = Progress
        }, ct);
        var demo = info.Mode == "demo";
        if (output.Findings.Count == 0) return (output.Summary, null, output.Usage, false);
        var claims = output.Findings.Where(f => demo || f.Action == "unchanged" || (f.SourceIndexes.Length > 0 &&
                f.SourceIndexes.All(i => i >= 0 && i < output.Sources.Count)))
            .Select(f => new Claim(f.Text, f.SourceIndexes, f.Confidence, Kind: f.Kind, Topic: f.Topic, Action: f.Action, ArtifactId: f.ArtifactId)).ToArray();
        if (claims.Length == 0) throw AtlasProblem.Invalid("No supported findings.");
        var added = new Contribution(demo ? "simulated research" : "research synthesis", output.Summary,
            $"{info.Mode} / {info.Model}", demo ? "Simulation only. No web or model calls." :
            "Source URLs were observed by the provider. Findings and summaries are interpretations. Check primary evidence.",
            claims, output.Sources.Select(s => new Reference(s.Title, s.Url, s.Excerpt)).ToArray(), output.Subject,
            output.ReuseSnapshot, output.RelatedSnapshot, output.InheritSnapshot);
        return (output.Summary, added, output.Usage, false);
    }
}
