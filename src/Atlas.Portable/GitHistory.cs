using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Atlas.Portable;

/// <summary>Read a portable store at a committed revision without changing the worktree.</summary>
public sealed partial class GitHistory(string root) : IHistoryAdapter
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal string GitRead(params string[] args) => Run(root, null, args);

    internal byte[] GitBytes(string? input, params string[] args) => Execute(root, input, args).Output;

    private static string Run(string directory, string? input, params string[] args) =>
        Utf8.GetString(Execute(directory, input, args).Output);

    private static (int ExitCode, string Output) TryRun(string directory, string? input, params string[] args)
    {
        var (code, bytes) = Execute(directory, input, args, allowFailure: true);
        return (code, Utf8.GetString(bytes));
    }

    // Use the selected store as the working directory. Git resolves literal paths
    // for log and ls-tree relative to it, including in a subfolder of a worktree.
    private static (int ExitCode, byte[] Output) Execute(string directory, string? input, string[] args, bool allowFailure = false)
    {
        var none = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        var start = GitRuntime.Local(directory, none, null, args);
        start.Environment["GIT_CONFIG_GLOBAL"] = none;
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        // check-ignore accepts only plain file names. Its inputs are fixed by ATLAS.
        if (args[0] != "check-ignore") start.Environment["GIT_LITERAL_PATHSPECS"] = "1";
        start.StandardInputEncoding = Utf8;
        try
        {
            using var process = Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var stop = timeout.Token.Register(() =>
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
            });
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            async Task Send()
            {
                using var writer = process.StandardInput;
                if (input != null) await writer.WriteAsync(input);
            }
            var sent = Send();
            using var output = new MemoryStream();
            var buffer = new byte[65536];
            int count;
            while ((count = process.StandardOutput.BaseStream.Read(buffer)) != 0)
            {
                if (output.Length + count > 32 * 1024 * 1024)
                {
                    process.Kill(true);
                    throw new InvalidDataException("Git output exceeds 32 MiB.");
                }
                output.Write(buffer, 0, count);
            }
            process.WaitForExit();
            errors.GetAwaiter().GetResult();
            if (timeout.IsCancellationRequested || (!allowFailure && process.ExitCode != 0))
                throw new InvalidDataException($"Git {args[0]} failed. Check the repository and revision.");
            if (process.ExitCode == 0) sent.GetAwaiter().GetResult();
            return (process.ExitCode, output.ToArray());
        }
        catch (Win32Exception e) { throw new InvalidDataException(GitRuntime.Unavailable, e); }
    }

    public string StoreHistory() => Log(".atlas/");

    public string History(string id)
    {
        Store.ValidateId(id);
        return Log($".atlas/records/{id}.md");
    }

    private string Log(string path)
    {
        var (exit, output) = TryRun(root, null, "log", "--no-show-signature", "--no-notes", "--no-patch",
            "--no-ext-diff", "--no-textconv", "--no-color", "--no-follow", "--format=%H %cI %s", "HEAD", "--", path);
        if (exit == 0) return output;

        if (exit == 128 && IsUnborn()) return "";
        throw new InvalidDataException("Git log failed. Check the repository and revision.");
    }

    // An existing, empty checkout has a symbolic HEAD but no branch ref.
    // A dangling commit, invalid loose ref or broken checkout must fail closed.
    private bool IsUnborn()
    {
        var (status, name) = TryRun(root, null, "symbolic-ref", "--quiet", "HEAD");
        var branch = name.TrimEnd();
        if (status != 0 || !branch.StartsWith("refs/heads/", StringComparison.Ordinal) ||
            TryRun(root, null, "show-ref", "--verify", "--quiet", branch).ExitCode != 1) return false;
        var path = GitRead("rev-parse", "--git-path", branch).TrimEnd('\n', '\r');
        return !Path.Exists(Path.GetFullPath(path, Path.GetFullPath(root)));
    }

    public string Resolve(string revision)
    {
        if (string.IsNullOrWhiteSpace(revision) || revision[0] == '-' || revision.Length > 256 ||
            revision.Any(c => !char.IsAsciiLetterOrDigit(c) && !"_./^-~".Contains(c)))
            throw new ArgumentException("Expected a Git commit, branch or tag.");
        var commit = GitRead("rev-parse", "--verify", "--end-of-options", revision + "^{commit}").Trim();
        RequireCommitId(commit);
        return commit;
    }

    internal static bool IsCommitId(string revision) =>
        revision is { Length: 40 or 64 } && revision.All(char.IsAsciiHexDigit);

    internal static void RequireCommitId(string revision)
    {
        if (!IsCommitId(revision)) throw new InvalidDataException("Expected a resolved Git commit ID.");
    }

    internal sealed record Entry(string Mode, string Oid, string File);

    internal IEnumerable<Entry> Tree(string revision, params string[] paths)
    {
        var data = GitRead(["ls-tree", "-z", revision, "--", ..paths]);
        foreach (var row in data.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.Split('\t', 2);
            if (fields.Length != 2 || fields[0].Split(' ') is not [var mode, _, var oid])
                throw new InvalidDataException("Invalid Git tree entry.");
            yield return new Entry(mode, oid, fields[1]);
        }
    }

    public IReadOnlyList<Lesson> ReadAt(string revision)
    {
        RequireCommitId(revision);
        // Read the immediate children only. Reject symbolic links at every level.
        var atlas = Tree(revision, ".atlas").SingleOrDefault();
        if (atlas == null) return [];
        if (atlas.Mode != "040000") throw new InvalidDataException("Expected a directory at .atlas.");
        var manifest = Tree(revision, ".atlas/atlas.json").SingleOrDefault();
        if (manifest?.Mode is not ("100644" or "100755"))
            throw new InvalidDataException("Missing or invalid .atlas/atlas.json manifest.");
        Store.ValidateManifest(GitRead("cat-file", "blob", manifest.Oid).TrimStart('\uFEFF'));
        var records = Tree(revision, ".atlas/records").SingleOrDefault();
        if (records == null) return [];
        if (records.Mode != "040000") throw new InvalidDataException("Expected a directory at .atlas/records.");
        var entries = Tree(revision, ".atlas/records/").ToArray();
        if (entries.Any(x => x.Mode is not ("100644" or "100755")))
            throw new InvalidDataException("Expected regular files in .atlas/records.");
        var files = entries.Where(x => x.File.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.File, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) return [];
        if (files.Any(x => !x.File.EndsWith(".md", StringComparison.Ordinal)))
            throw new InvalidDataException("Use the lowercase .md extension.");
        var data = GitBytes(string.Join('\n', files.Select(x => x.Oid)) + "\n", "cat-file", "--batch");
        var lessons = new List<Lesson>(files.Length);
        int pos = 0;
        foreach (var file in files)
        {
            var end = Array.IndexOf(data, (byte)'\n', pos);
            if (end < 0 || Utf8.GetString(data, pos, end - pos).Split(' ') is not [var oid, "blob", var length]
                || oid != file.Oid || !int.TryParse(length, out var size) || size < 0 || size > data.Length - end - 2)
                throw new InvalidDataException("Incomplete Git snapshot.");
            var text = Utf8.GetString(data, end + 1, size);
            lessons.Add(Store.Parse(text, Path.GetFileNameWithoutExtension(file.File)));
            pos = end + size + 2;
        }
        return lessons;
    }
}
