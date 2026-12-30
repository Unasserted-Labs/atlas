using System.Text.RegularExpressions;

namespace Atlas.Search;

/// <summary>Immutable for one expertise revision. Score lesson text and specialist metadata separately
/// so linking the same lesson into another specialist doesn't change its document frequency.</summary>
internal sealed class KeywordIndex(Dictionary<string,string> search, Dictionary<string,string> topics,
    Func<string, string, int, int, bool>? ignorePart = null)
{
    private readonly Field bodies = new(search, ignorePart);
    private readonly Field metadata = new(topics, ignorePart);

    public (double Body, double Topic) Score(string id, string specialist, string[] terms) =>
        (bodies.Score(id, terms), metadata.Score(specialist, terms));

    private static readonly Regex Word = new(
        @"[\p{L}\p{M}\p{Nd}]+(?:[./_\\-][\p{L}\p{M}\p{Nd}]+)*(?:\+\+|#)?",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    private static readonly char[] Separators = ['.', '/', '_', '-'];
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "are", "as", "at", "be", "by", "can", "did", "do", "does", "for", "from", "how",
        "i", "in", "is", "it", "of", "on", "or", "our", "should", "the", "this", "to", "we", "what",
        "when", "where", "which", "why", "with", "would", "you"
    };

    public static string[] Terms(string query, Func<string, string, int, int, bool>? ignorePart = null) =>
        Tokens(query, ignorePart).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    private static IEnumerable<string> Tokens(string text, Func<string, string, int, int, bool>? ignorePart)
    {
        foreach (Match match in Word.Matches(text))
        {
            // Keep compound terms alongside their parts so a label also matches individual words.
            var word = match.Value.Replace('\\', '/');
            if (word.IndexOfAny(Separators) >= 0) yield return word.ToLowerInvariant();
            var slash = word.LastIndexOf('/');
            if (slash >= 0 && word.LastIndexOf('.') > slash)
                yield return word[(slash + 1)..].ToLowerInvariant();
            var parts = word.Split(Separators);
            for (int p = 0; p < parts.Length; p++)
            {
                var part = parts[p];
                var lower = part.ToLowerInvariant();
                if (ignorePart?.Invoke(word, lower, p, parts.Length) == true) continue;
                if (!StopWords.Contains(lower)) yield return lower;
                var start = 0;
                for (var i = 1; i < part.Length; i++)
                {
                    if (!char.IsUpper(part[i]) || !(char.IsLower(part[i - 1]) ||
                        i + 1 < part.Length && char.IsLower(part[i + 1]))) continue;
                    var segment = lower[start..i];
                    if (!StopWords.Contains(segment)) yield return segment;
                    start = i;
                }
                if (start > 0 && !StopWords.Contains(lower[start..])) yield return lower[start..];
            }
        }
    }

    private sealed class Field
    {
        private readonly Dictionary<string, Dictionary<string,double>> documents;
        public Field(Dictionary<string,string> source, Func<string, string, int, int, bool>? ignorePart)
        {
            documents = new(source.Comparer);
            var frequencies = new Dictionary<string,int>();
            long total = 0;
            foreach (var (id, text) in source)
            {
                var weights = documents[id] = new();
                foreach (var token in Tokens(text, ignorePart))
                {
                    weights[token] = weights.GetValueOrDefault(token) + 1;
                    total++;
                }
                foreach (var token in weights.Keys)
                    frequencies[token] = frequencies.GetValueOrDefault(token) + 1;
            }
            if (total == 0) return;

            // Precompute BM25 weights once per revision. Query time only needs dictionary lookups.
            const double k1 = 1.2, b = 0.75;
            var average = (double)total / documents.Count;
            foreach (var weights in documents.Values)
            {
                var normalization = k1 * (1 - b + b * weights.Values.Sum() / average);
                foreach (var (term, count) in weights)
                {
                    var idf = Math.Log((documents.Count + 1.0) / (frequencies[term] + 0.5));
                    weights[term] = idf * count * (k1 + 1) / (count + normalization);
                }
            }
        }

        public double Score(string key, string[] terms)
        {
            var weights = documents[key];
            double score = 0;
            foreach (var term in terms) score += weights.GetValueOrDefault(term);
            return score;
        }
    }
}
