using System.Text;
using Atlas.Portable;
using static Atlas.Portable.GitHistory;

namespace Atlas.Adapters.Git;

public sealed partial class GitAdapter
{
    public void ValidateSource(Lesson lesson)
    {
        if (InvalidSource(lesson) is { } error) throw new InvalidDataException(error.Detail);
    }

    private static Finding? InvalidSource(Lesson lesson)
    {
        if (lesson.Path is { } path &&
            (string.IsNullOrWhiteSpace(path) || path.Length > 512 || path.Any(char.IsControl) ||
             path.IndexOfAny(['\\', ':', '<', '>', '"', '|', '?', '*']) >= 0 ||
             path.Split('/').Any(part => part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
                 part.Equals(".git", StringComparison.OrdinalIgnoreCase) || Store.IsDeviceName(part))))
            return new(lesson.Id, "unsafe-source", "Specify a portable repository-relative file path using forward slashes.");
        if (lesson.Revision != null && !IsCommitId(lesson.Revision))
            return new(lesson.Id, "unknown-revision", "Provide a full Git commit ID for revision.");
        return null;
    }

    public IEnumerable<Finding> CheckSources(IReadOnlyList<Lesson> records, string? revision)
    {
        if (revision != null) RequireCommitId(revision);
        // A hand-edited file or another adapter can supply arbitrary source metadata.
        // Only use validated paths and pins in filesystem calls or Git arguments.
        var valid = new List<Lesson>();
        foreach (var lesson in records)
        {
            if (InvalidSource(lesson) is { } error) yield return error;
            else valid.Add(lesson);
        }

        var current = new Dictionary<string, Entry>();
        var paths = valid.Where(x => x.Path != null).Select(x => x.Path!).Distinct().ToArray();
        if (revision != null)
        {
            foreach (var chunk in paths.Chunk(24))
                foreach (var entry in history.Tree(revision, chunk)) current[entry.File] = entry;
        }
        else
        {
            var hash = new List<string>();
            var pinned = valid.Where(x => x.Revision != null).Select(x => x.Path).ToHashSet();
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
                var ids = history.GitRead(["hash-object", "--no-filters", "--", ..chunk]).Split('\n');
                for (int i = 0; i < chunk.Length; i++)
                    current[chunk[i]] = new Entry("100644", ids[i].Trim(), chunk[i]);
            }
        }

        var normalized = new Dictionary<string, string?>();
        bool Matches(Entry source, Entry baseline)
        {
            if (source.Oid == baseline.Oid) return true;
            if (revision != null) return false;
            if (!normalized.TryGetValue(source.File, out var oid))
                normalized[source.File] = oid = NormalizedTextOid(source.File);
            return oid == baseline.Oid;
        }

        foreach (var group in valid.GroupBy(x => x.Revision))
        {
            var baseline = new Dictionary<string, Entry>();
            bool unknown = false;
            if (group.Key != null)
            {
                try
                {
                    var basis = history.Resolve(group.Key);
                    if (!basis.Equals(group.Key, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Expected a full Git commit ID.");
                    foreach (var chunk in group.Where(x => x.Path != null).Select(x => x.Path!).Distinct().Chunk(24))
                        foreach (var entry in history.Tree(basis, chunk)) baseline[entry.File] = entry;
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
            var attrs = history.GitRead("check-attr", "-z", "text", "eol", "--", path).Split('\0');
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
            var oid = history.GitBytes(text.Replace("\r\n", "\n"), "hash-object", "--no-filters", "--stdin");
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
