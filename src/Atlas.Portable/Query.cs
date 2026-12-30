using System.Text;
using Atlas.Api.Continuity;

namespace Atlas.Portable;

public sealed partial class Query(string root)
{
    private IReadOnlyList<Lesson> Read(string? commit) =>
        commit == null ? new Store(root).ReadAll() : Snapshot(commit);

    public IReadOnlyList<Lesson> All(string? at = null) => Read(at == null ? null : Resolve(at));

    public IReadOnlyList<Lesson> Search(string term, string? at = null) => Rank(All(at), term);

    private static IReadOnlyList<Lesson> Rank(IEnumerable<Lesson> source, string term)
    {
        var records = source.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (string.IsNullOrWhiteSpace(term)) return records;
        var words = KeywordIndex.Terms(term);
        if (words.Length == 0) return [];
        var index = new KeywordIndex(
            records.ToDictionary(x => x.Id, x => $"{x.Body} {x.Evidence}"),
            records.ToDictionary(x => x.Id, x => $"{x.Id} {x.Title} {x.Scope} {x.Kind} {x.Key} {x.Choice} {x.Path}"));

        double Score(Lesson x)
        {
            var (body, topic) = index.Score(x.Id, x.Id, words);
            var path = x.Path != null && words.Contains(x.Path, StringComparer.OrdinalIgnoreCase);
            return body + 2 * topic + (path ? 10 : 0);
        }

        return records.Select(x => (Record: x, Score: Score(x))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Select(x => x.Record).ToArray();
    }

    public string Context(string task, int budget, string? at = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var commit = at == null ? null : Resolve(at);
        var accepted = Read(commit).Where(x => x.Status == "accepted").ToArray();
        var ranked = Rank(accepted, task);
        if (ranked.Count == 0) return "";
        // Check competing choices against the entire accepted set even when the
        // task only names one side. Never truncate advice or its qualifications.
        var issues = Inspect(accepted, ranked, commit).ToLookup(x => x.Id);
        var result = new StringBuilder();
        bool Append(string line)
        {
            var cost = Utf8.GetByteCount(line) + 1;
            if (cost > budget) return false;
            result.Append(line).Append('\n');
            budget -= cost;
            return true;
        }
        foreach (var record in ranked)
        {
            var findings = issues[record.Id].ToArray();
            foreach (var issue in findings)
            {
                var warning = $"! {issue.Code} [{issue.Id}]";
                if (!Append($"{warning} {issue.Detail}")) Append(warning);
            }
            if (findings.Any(x => x.Code != "duplicate")) continue;
            var path = record.Path == null ? "" : $" ({record.Path})";
            var choice = record.Key == null ? "" : $" {record.Key}={record.Choice}.";
            var body = string.Join(' ', record.Body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var lead = $"[{record.Id}] {record.Scope} | {record.Title}{choice}";
            if (!Append($"{lead} — {body} | {record.Evidence}{path}"))
                Append($"[{record.Id}] {record.Scope}{choice} — {body}{path}");
        }
        return result.ToString();
    }

    public IReadOnlyList<Finding> Audit(string? at = null)
    {
        var commit = at == null ? null : Resolve(at);
        var accepted = Read(commit).Where(x => x.Status == "accepted").ToArray();
        return Inspect(accepted, accepted, commit).OrderBy(x => x.Id, StringComparer.Ordinal)
            .ThenBy(x => x.Code, StringComparer.Ordinal).ToArray();
    }

    private IEnumerable<Finding> Inspect(Lesson[] all, IReadOnlyList<Lesson> selected, string? commit)
    {
        var decisions = all.Where(x => x.Key != null).ToLookup(x => (x.Scope, x.Key));
        var duplicates = all.ToLookup(x => (x.Scope, x.Body));
        foreach (var record in selected)
        {
            var peers = decisions[(record.Scope, record.Key)];
            var conflict = peers.FirstOrDefault(x => x.Choice != record.Choice);
            if (conflict != null)
                yield return new(record.Id, "conflict", $"Review {record.Scope} / {record.Key} with [{conflict.Id}] before use.");
            var duplicate = duplicates[(record.Scope, record.Body)].Concat(peers.Where(x => x.Choice == record.Choice))
                .FirstOrDefault(x => x.Id != record.Id);
            if (duplicate != null)
                yield return new(record.Id, "duplicate", $"Check overlap with [{duplicate.Id}].");
        }
        foreach (var finding in Sources(selected, commit)) yield return finding;
    }

    private IEnumerable<Finding> Sources(IReadOnlyList<Lesson> records, string? commit)
    {
        var current = new Dictionary<string, Entry>();
        var paths = records.Where(x => x.Path != null).Select(x => x.Path!).Distinct().ToArray();
        if (commit != null)
        {
            foreach (var chunk in paths.Chunk(24))
                foreach (var entry in Tree(commit, chunk)) current[entry.File] = entry;
        }
        else
        {
            var hash = new List<string>();
            var pinned = records.Where(x => x.Revision != null).Select(x => x.Path).ToHashSet();
            foreach (var path in paths)
            {
                try
                {
                    if (SourceExists(path))
                    {
                        current[path] = new Entry("100644", "", path);
                        if (pinned.Contains(path)) hash.Add(path);
                    }
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    current[path] = new Entry("unsafe", "", path);
                }
            }
            foreach (var chunk in hash.Chunk(24))
            {
                var ids = GitRead(["hash-object", "--no-filters", "--", ..chunk]).Split('\n');
                for (int i = 0; i < chunk.Length; i++)
                    current[chunk[i]] = new Entry("100644", ids[i].Trim(), chunk[i]);
            }
        }

        var normalized = new Dictionary<string, string?>();
        bool Matches(Entry source, Entry baseline)
        {
            if (source.Oid == baseline.Oid) return true;
            if (commit != null) return false;
            if (!normalized.TryGetValue(source.File, out var oid))
                normalized[source.File] = oid = NormalizedTextOid(source.File);
            return oid == baseline.Oid;
        }

        foreach (var group in records.GroupBy(x => x.Revision))
        {
            var baseline = new Dictionary<string, Entry>();
            bool unknown = false;
            if (group.Key != null)
            {
                try
                {
                    var basis = Resolve(group.Key);
                    foreach (var chunk in group.Where(x => x.Path != null).Select(x => x.Path!).Distinct().Chunk(24))
                        foreach (var entry in Tree(basis, chunk)) baseline[entry.File] = entry;
                }
                catch (InvalidDataException) { unknown = true; }
            }
            foreach (var lesson in group)
            {
                if (unknown) yield return new(lesson.Id, "unknown-revision", $"Cannot verify {group.Key}.");
                if (lesson.Path is not { } path) continue;
                if (!current.TryGetValue(path, out var source))
                    yield return new(lesson.Id, "missing-source", path);
                else if (source.Mode is not ("100644" or "100755"))
                    yield return new(lesson.Id, "unsafe-source", path);
                else if (!unknown && group.Key != null &&
                    (!baseline.TryGetValue(path, out var old) || old.Mode is not ("100644" or "100755") || !Matches(source, old)))
                    yield return new(lesson.Id, "stale-source", $"Recheck {path} against {group.Key}.");
            }
        }
    }

    // Git stores LF for explicitly CRLF-checked-out text. Reproduce just that
    // conversion for small UTF-8 sources without running repository filters.
    private string? NormalizedTextOid(string path)
    {
        try
        {
            var attrs = GitRead("check-attr", "-z", "text", "eol", "--", path).Split('\0');
            if (attrs is not [_, "text", "set" or "auto", _, "eol", "crlf", ""] || !SourceExists(path))
                return null;
            using var file = File.OpenRead(Path.Combine(root, path));
            var size = file.Length;
            if (size > 1024 * 1024) return null;
            var bytes = new byte[size];
            file.ReadExactly(bytes);
            if (file.ReadByte() != -1) return null;
            var text = Utf8.GetString(bytes);
            if (!text.Contains("\r\n", StringComparison.Ordinal) ||
                text.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n'))) return null;
            var oid = GitBytes(text.Replace("\r\n", "\n"), "hash-object", "--no-filters", "--stdin");
            return Utf8.GetString(oid).Trim();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            return null;
        }
    }

    private bool SourceExists(string path)
    {
        var parts = path.Split('/');
        var dir = root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            dir = Path.Combine(dir, parts[i]);
            if (!Store.IsDirectory(dir)) return false;
        }
        return Store.IsFile(Path.Combine(dir, parts[^1]));
    }
}
