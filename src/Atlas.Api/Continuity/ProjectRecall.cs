using System.Text.Json;
using System.Text.RegularExpressions;
using Atlas.Api.Context;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record TurnEvidence(string Id, DateTime Created, string? Revision, string Prompt, string Answer);
public sealed record RecallPackage(TurnEvidence[] Evidence);

/// <summary>Deterministic, bounded retrieval. Never includes current-session turns or model-authored text by itself.</summary>
internal sealed class ProjectRecall
{
    private const int SessionBudget = 800;
    private static readonly HashSet<string> Noise = new(("let lets now again continue project work working " +
        "need keep should like just make some here there will they them your when then please code update " +
        "before after also still into next start current instead don not their does which could set improve optimize optimization feature changes previous existing").Split(' '));
    private static readonly Regex Decision = new(
        @"\b(?:decided|keep|instead|rejected|correction|actually|never|avoid|must|don['’]t|do not|no longer)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static string[] Terms(string text) => ExpertiseRouter.Terms(text)
        .Where(t => t.Length >= 3 && !Noise.Contains(t)).ToArray();

    // Disposable postings scoped to one checkout. Rebuild on open, never rescan every transcript for a prompt.
    private sealed record IndexedTurn(ProjectTurn Source, HashSet<string> UserTerms, bool Decision);
    private readonly Dictionary<string, List<IndexedTurn>> postings = [];
    private readonly Dictionary<string, IndexedTurn> active = [];
    private readonly Dictionary<string, Dictionary<string, RecallReceipt>> reservations = [];

    public void Index(ProjectTurn turn)
    {
        if (turn.Recall is { Tokens: > 0 } recall)
        {
            if (!reservations.TryGetValue(turn.SessionId, out var log)) reservations[turn.SessionId] = log = [];
            log[turn.Id] = recall;
        }
        if (turn.Status != "completed" || turn.Conflict)
        {
            active.Remove(turn.Id);
            return;
        }
        if (active.ContainsKey(turn.Id)) return; // Fetch telemetry can change, but source text cannot.
        var item = new IndexedTurn(turn, Terms(turn.Prompt!).ToHashSet(), Decision.IsMatch(turn.Prompt!));
        active.Add(turn.Id, item);
        foreach (var term in item.UserTerms.Union(Terms(turn.Answer!)))
        {
            if (!postings.TryGetValue(term, out var matches)) postings[term] = matches = [];
            matches.Add(item);
        }
    }

    public RecallReceipt Select(string session, string prompt)
    {
        var previous = reservations.GetValueOrDefault(session)?.Values.ToArray() ?? [];
        var remaining = SessionBudget - previous.Sum(r => r.Tokens);
        if (remaining < 150) return new([], 0, 0, "Session evidence budget reached.");
        var seen = previous.SelectMany(r => r.Ids).ToHashSet();
        var query = Terms(prompt);
        if (query.Length == 0) return new([], 0, 0, "No distinctive query terms.");

        var scores = new Dictionary<string, (int User, int Other, bool Distinctive)>();
        foreach (var word in query)
        {
            if (!postings.TryGetValue(word, out var matches)) continue;
            foreach (var item in matches)
            {
                var id = item.Source.Id;
                if (item.Source.SessionId == session || !active.ContainsKey(id) || seen.Contains(id)) continue;
                var score = scores.GetValueOrDefault(id);
                if (item.UserTerms.Contains(word))
                {
                    score.User++;
                    score.Distinctive |= word.Length >= 7 || word.Any(char.IsDigit);
                }
                else score.Other++;
                scores[id] = score;
            }
        }
        var candidates = scores.Where(x => x.Value.User + x.Value.Other >= 2 || x.Value.Distinctive)
            .Select(x => (Turn: active[x.Key].Source,
                Score: 4 * x.Value.User + x.Value.Other + (active[x.Key].Decision ? 5 : 0)))
            .OrderByDescending(t => t.Score).ThenByDescending(t => t.Turn.Created)
            .ThenBy(t => t.Turn.Id, StringComparer.Ordinal).ToArray();
        List<ProjectTurn> selected = [];
        var tokens = 0;
        foreach (var item in candidates.Take(24))
        {
            var package = Package([..selected, item.Turn], prompt);
            var cost = ContextPolicy.EstimateTokens(JsonSerializer.Serialize(package, JsonSerializerOptions.Web));
            if (cost > remaining) continue;
            selected.Add(item.Turn);
            tokens = cost;
            if (selected.Count == 3) break;
        }
        var reason = selected.Count > 0 ? "Matched prior project terms. User decisions and recent ties rank first."
            : candidates.Length > 0 ? "Matches exceed the remaining session budget." : "No new relevant completed turns.";
        return new(selected.Select(t => t.Id).ToArray(), candidates.Length - selected.Count, tokens, reason);
    }

    public static RecallPackage Package(ProjectTurn[] selected, string query)
    {
        var terms = Terms(query);
        return new(selected.Select(t => new TurnEvidence(t.Id, t.Created, t.Revision,
            Excerpt(t.Prompt!, terms, 480), Excerpt(t.Answer!, terms, 320))).ToArray());
    }

    private static string Excerpt(string text, string[] query, int limit)
    {
        if (text.Length <= limit) return text;
        var match = query.Select(t => text.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Clamp(match - limit / 3, 0, text.Length - limit);
        if (char.IsLowSurrogate(text[start])) start--;
        var end = start + limit;
        if (char.IsHighSurrogate(text[end - 1])) end--;
        return (start == 0 ? "" : "…") + text[start..end] + (end == text.Length ? "" : "…");
    }
}
