using System.Text.RegularExpressions;
using Atlas.Api.Context;
using Atlas.Api.Research;
using static Atlas.Api.Specialists.LibraryText;

namespace Atlas.Api.Specialists;

public sealed partial class SpecialistLibrary
{
    private sealed record History(ChatTurn[] Turns, int Tokens, bool Excerpted, int Omitted);

    // Keep a contiguous suffix of complete exchanges. If even the newest exchange is too
    // large, keep both speakers and mark the abridgement. Never edit the stored transcript.
    private History Recent(string session, int tokens, string question)
    {
        var latest = new PriorityQueue<SpecialistRun, DateTime>();
        var completed = 0;
        foreach (var run in store.Runs())
        {
            if (run.SessionId != session || run.Status != "completed" || run.Answer is null) continue;
            completed++;
            latest.Enqueue(run, run.CreatedAt);
            if (latest.Count > 16) latest.Dequeue();
        }
        List<ChatTurn> turns = [];
        var excerpted = false;
        int Cost() => ContextPolicy.EstimateTokens(Encode(turns));
        foreach (var t in latest.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.CreatedAt))
        {
            turns.InsertRange(0, [new("user", t.Plan.Text), new("assistant", t.Answer!)]);
            if (Cost() <= tokens) continue;
            turns.RemoveRange(0, 2);
            if (turns.Count > 0) break;
            var request = Excerpt(t.Plan.Text, tokens / 4, question);
            var remaining = tokens - ContextPolicy.EstimateTokens(Encode(request)) - 64;
            turns.Add(new("user", request));
            turns.Add(new("assistant", Excerpt(t.Answer!, remaining, question)));
            excerpted = true;
            break;
        }
        return new([.. turns], turns.Count == 0 ? 0 : Cost(), excerpted, completed - turns.Count / 2);
    }

    // A long, unpunctuated paragraph can still contain a useful conclusion near the end.
    private static IEnumerable<string> Sections(string text)
    {
        while (text.Length > 600)
        {
            var boundary = text.LastIndexOf(' ', 499, 240);
            if (boundary < 0) boundary = char.IsHighSurrogate(text[399]) ? 399 : 400;
            yield return text[..boundary];
            text = text[boundary..];
        }
        yield return text;
    }

    // Prefer headings, numbered options and recommendation sentences even when buried in
    // the middle of a response. Fill remaining space with relevant prose in reading order.
    private static string Excerpt(string text, int budget, string question)
    {
        if (ContextPolicy.EstimateTokens(Encode(text)) <= budget) return text;
        const string marker = "[Excerpts from this turn. Some text omitted.]\n";
        var terms = ExpertiseRouter.Terms(question);
        var lines = Regex.Split(text, @"\r?\n+|(?<=[.!?])(?<!\d\.)\s+|(?<=\s)(?=\d{1,2}[.)]\s|(?:prototype|option|recommendation)\s+\d\b)", RegexOptions.IgnoreCase)
            .SelectMany(Sections).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
        var remaining = budget - ContextPolicy.EstimateTokens(Encode(marker));
        var selected = new SortedDictionary<int, string>();
        int Score(string line, int i)
        {
            var lead = Clip(line, 300);
            var score = Regex.IsMatch(lead, @"^(?:[#*>\s-]*)(?:\d{1,2}[.):]|\w+\s+\d{1,2}\b)") ? 80 :
                Regex.IsMatch(lead, @"^(?:#|[-*•]|\|)|\b(?:recommend|suggest|propose|options?|prototypes?|conclusion)\b",
                    RegexOptions.IgnoreCase) ? 40 : 0;
            return score + Math.Min(20, ExpertiseRouter.Terms(lead).Count(terms.Contains) * 5)
                + (i == lines.Length - 1 ? 12 : i == 0 ? 10 : 0);
        }
        foreach (var i in Enumerable.Range(0, lines.Length).OrderByDescending(i => Score(lines[i], i)).ThenByDescending(i => i))
        {
            if (remaining < 18) break;
            var line = lines[i];
            var end = line.Length;
            string part;
            int cost;
            do
            {
                part = Clip(line, end);
                cost = ContextPolicy.EstimateTokens(Encode(part)) + 2;
                end /= 2;
            } while (cost > remaining && end > 8);
            if (cost <= remaining) { selected[i] = part; remaining -= cost; }
        }
        return marker + string.Join("\n", selected.Values);
    }
}
