using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Atlas.Api.Context;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record TurnEvidence(string Id, DateTime Created, string? Revision, string Prompt, string Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Caution = null);
public sealed record RecallPackage(TurnEvidence[] Evidence);

/// <summary>One index per checkout. Only untrusted excerpts cross the MCP boundary.</summary>
internal sealed class ProjectRecall
{
    private const int SessionBudget = 800;
    private static readonly HashSet<string> LegacyNoise = new(("let lets now again continue project work working " +
        "need keep should like just make some here there will they them your when then please code update " +
        "before after also still into next start current instead don not their does which could set improve " +
        "optimize optimization feature changes previous existing").Split(' '));
    private static readonly HashSet<string> Noise = new(LegacyNoise.Concat(("add fix change actually never must avoid " +
        "correction decided rejected longer want replace prefer because use check take sure performance handling " +
        "support currently review following based through adjust provide analyze describe already later first").Split(' ')));
    private static readonly HashSet<string> Generic = ["settings", "interface", "component", "components", "service",
        "simulation", "application", "testing", "problem", "configuration", "function", "functions", "integration"];
    private static readonly Regex Decision = new(
        @"\b(?:decided|keep|instead|rejected|correction|actually|never|avoid|must|don['’]t|do not|no longer)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal static string[] Terms(string text) => ExpertiseRouter.Terms(text)
        .Where(t => (t.Length >= 3 || t is "ui" or "ux" or "db" or "ai") && !Noise.Contains(t)).ToArray();
    internal static bool Distinctive(string word) =>
        word.Any(char.IsDigit) || word.Length >= 7 && !Generic.Contains(word);

    private sealed record IndexedTurn(ProjectTurn Source, HashSet<string> UserTerms, bool Decision,
        float[]? Vector, float[][] Phrases);
    private readonly Dictionary<string, HashSet<string>> postings = [];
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
        if (active.ContainsKey(turn.Id)) return;
        var user = Terms(turn.Prompt!);
        var model = LocalEmbedding.Model;
        // Keep short concept windows so a decision embedded in a long engineering prompt can still match.
        var phrases = model == null || user.Length <= 2 ? [] : user.Zip(user.Skip(1))
            .Take(6).Select(p => model.Encode([p.First, p.Second])).OfType<float[]>().ToArray();
        active[turn.Id] = new(turn, user.ToHashSet(), Decision.IsMatch(turn.Prompt!), model?.Encode(user), phrases);
        foreach (var term in user.Union(Terms(turn.Answer!)))
        {
            if (!postings.TryGetValue(term, out var matches)) postings[term] = matches = [];
            matches.Add(turn.Id);
        }
    }

    private sealed record Match(string Id, double Score, string Reason);

    // Only consider strong local similarity, or keep quiet. A single generic query word is insufficient.
    private IEnumerable<Match> Matches(string[] query, string prompt, ProjectTree tree)
    {
        var scores = new Dictionary<string, (int User, int Other, bool Distinctive)>();
        foreach (var word in query)
        {
            if (!postings.TryGetValue(word, out var matches)) continue;
            foreach (var id in matches)
            {
                if (!active.TryGetValue(id, out var item)) continue;
                var score = scores.GetValueOrDefault(id);
                if (item.UserTerms.Contains(word))
                {
                    score.User++;
                    score.Distinctive |= Distinctive(word);
                }
                else score.Other++;
                scores[id] = score;
            }
        }
        foreach (var (id, score) in scores)
            if (score.User + score.Other >= 2 || score.Distinctive)
                yield return new(id, Math.Min(20, 4 * score.User + score.Other), "shared terms");

        var pathQuery = prompt.Replace('\\', '/');
        var vector = query.Length >= 2 ? LocalEmbedding.Model?.Encode(query) : null;
        foreach (var (id, item) in active)
        {
            if (item.Source.Paths?.Any(path => pathQuery.Contains(path, StringComparison.OrdinalIgnoreCase)) == true)
                yield return new(id, 24, "edited file");
            if (vector == null || item.Vector == null) continue;
            var similarity = LocalEmbedding.Dot(vector, item.Vector);
            foreach (var phrase in item.Phrases) similarity = Math.Max(similarity, LocalEmbedding.Dot(vector, phrase));
            if (similarity >= 0.72f && (!scores.TryGetValue(id, out var score) || score.User + score.Other < 2))
                yield return new(id, similarity * 10, "local similarity");
        }

        // A precise hit can reach a prior decision in the same file area even when the words changed.
        var direct = scores.Where(p => p.Value.User >= 2 || p.Value.Distinctive).Select(p => p.Key).ToHashSet();
        var querySet = query.ToHashSet();
        foreach (var group in tree.View().Specialists)
        {
            if (group.Hidden) continue;
            var byName = group.Aliases.Prepend(group.Name).Any(name =>
            {
                if (group.Kind == "path" && !group.Named)
                    return pathQuery.Contains(name + "/", StringComparison.OrdinalIgnoreCase);
                var words = Terms(name);
                return words.Length > 0 && words.All(querySet.Contains);
            });
            if (!byName && !group.TurnIds.Any(direct.Contains)) continue;
            foreach (var id in group.TurnIds)
            {
                if (byName) yield return new(id, group.Named ? 23 : 13, "specialist " + group.Name);
                else if (active[id].Decision && !direct.Contains(id))
                    yield return new(id, 5, "related decision in " + group.Name);
            }
        }
    }

    public RecallReceipt Select(string session, string prompt, ProjectTree tree, string? revision)
    {
        var previous = reservations.GetValueOrDefault(session)?.Values.ToArray() ?? [];
        var remaining = SessionBudget - previous.Sum(r => r.Tokens);
        if (remaining < 150) return new([], 0, 0, "Session evidence budget reached.");
        var seen = previous.SelectMany(r => r.Ids).ToHashSet();
        var query = Terms(prompt);
        if (query.Length == 0) return new([], 0, 0, "No distinctive query terms.");

        var replacements = tree.Replacements();
        var conflicts = tree.ConflictLinks(replacements).ToLookup(link => link.From, link => link.To);
        var corrections = replacements.Values.ToHashSet();
        var best = new Dictionary<string, Match>();
        foreach (var match in Matches(query, prompt, tree))
        {
            var id = match.Id;
            while (replacements.TryGetValue(id, out var newer)) id = newer;
            if (seen.Contains(id) || !active.TryGetValue(id, out var item) || item.Source.SessionId == session) continue;
            var score = match.Score + (item.Decision ? 5 : 0) + (corrections.Contains(id) ? 40 : 0);
            if (!best.TryGetValue(id, out var prior) || prior.Score < score)
                best[id] = new(id, score, match.Reason);
        }
        var ranked = best.Values.OrderByDescending(t => t.Score).ThenByDescending(t => active[t.Id].Source.Created)
            .ThenBy(t => t.Id, StringComparer.Ordinal);
        // Try each direct hit's live opponents immediately, without recursively walking the graph.
        IEnumerable<Match> Expand()
        {
            foreach (var hit in ranked.Take(24))
            {
                yield return hit;
                foreach (var id in conflicts[hit.Id].Order(StringComparer.Ordinal))
                    if (!seen.Contains(id) && active.TryGetValue(id, out var linked) && linked.Source.SessionId != session)
                        yield return new(id, hit.Score, "linked conflict");
            }
        }
        var candidates = Expand().DistinctBy(m => m.Id).ToArray();
        List<ProjectTurn> selected = [];
        List<string> reasons = [];
        Dictionary<string, string> cautions = [];
        var tokens = 0;
        foreach (var match in candidates.Take(24))
        {
            ProjectTurn[] trial = [..selected, active[match.Id].Source];
            // Recompute both sides' cautions before charging the serialized package.
            Dictionary<string, string> notesById = [];
            foreach (var turn in trial)
            {
                List<string> notes = [];
                if (corrections.Contains(turn.Id)) notes.Add("Owner linked a correction");
                if (conflicts.Contains(turn.Id))
                    notes.Add(conflicts[turn.Id].Any(id => !trial.Any(t => t.Id == id))
                        ? "Unresolved conflict. Opposing evidence omitted. Verify before use"
                        : "Unresolved conflict. Verify before use");
                if (turn.Revision != null && revision != null && revision != turn.Revision) notes.Add("Different Git revision");
                if (notes.Count > 0) notesById[turn.Id] = string.Join(". ", notes);
            }
            var package = Package(trial, prompt, notesById);
            var cost = ContextPolicy.EstimateTokens(JsonSerializer.Serialize(package, JsonSerializerOptions.Web));
            if (cost > remaining) continue;
            cautions = notesById;
            selected.Add(active[match.Id].Source);
            reasons.Add(match.Reason);
            tokens = cost;
            if (selected.Count == 3) break;
        }
        var reason = selected.Count > 0 ? "Matched " + string.Join(", ", reasons.Distinct()) + "."
            : best.Count > 0 ? "Matches exceed the remaining session budget." : "No new relevant completed turns.";
        if (cautions.Count > 0) reason += " " + string.Join(". ", cautions.Values.Distinct()) + ".";
        if (best.Keys.Any(id => corrections.Contains(id) && selected.All(t => t.Id != id)))
            reason += " A matching correction did not fit.";
        return new(selected.Select(t => t.Id).ToArray(), best.Keys.Union(candidates.Select(m => m.Id)).Count() - selected.Count, tokens, reason,
            Cautions: cautions.Count > 0 ? cautions : null, Version: 2, Conflicts: selected.Select(t => t.Id).Where(conflicts.Contains).ToArray());
    }

    public static RecallPackage Package(ProjectTurn[] selected, string query, Dictionary<string, string>? cautions = null, bool legacy = false)
    {
        var terms = legacy ? ExpertiseRouter.Terms(query).Where(t => t.Length >= 3 && !LegacyNoise.Contains(t)).ToArray() : Terms(query);
        return new(selected.Select(t => new TurnEvidence(t.Id, t.Created, t.Revision,
            Excerpt(t.Prompt!, terms, 480), Excerpt(t.Answer!, terms, 320), cautions?.GetValueOrDefault(t.Id))).ToArray());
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
