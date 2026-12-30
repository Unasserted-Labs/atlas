using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

/// <summary>Optional tool checkpoints use the folder’s Git object database. Only private read-only mounts use bare clones.</summary>
internal sealed class FolderJournal(string path, bool working = false)
{
    private const string Zero = "0000000000000000000000000000000000000000";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private string Prefix => working ? "refs/atlas/" + HostEvent.Key(Run(null, "rev-parse", "--show-prefix").TrimEnd()) + "/" : "refs/heads/";
    public string Ref(string branch) => Prefix + branch;
    private const int MaxBytes = 32 * 1024 * 1024;
    internal const string Empty = "empty";
    internal static bool IsOid(string s) => s is { Length: 40 } && s.All(char.IsAsciiHexDigitLower);

    private string Run(string? input, params string[] args)
    {
        var start = new ProcessStartInfo(GitRuntime.Executable)
        {
            WorkingDirectory = path, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("ATLAS_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
        GitRuntime.Configure(start);
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_ALLOW_PROTOCOL"] = "file";
        start.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        if (!working) start.Environment["GIT_DIR"] = path;
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        foreach (var arg in new[] { "-c", "user.name=ATLAS", "-c", "user.email=atlas@localhost",
            "-c", "core.hooksPath=" + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null"), "-c", "core.fsmonitor=false", "-c", "gc.auto=0" }.Concat(args))
            start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var stop = timeout.Token.Register(() =>
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
            });
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (input != null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            process.WaitForExit();
            var output = stdout.GetAwaiter().GetResult();
            _ = stderr.GetAwaiter().GetResult();
            if (process.ExitCode != 0)
                throw AtlasProblem.Conflict($"Expertise Git {args[0]} failed. Check the local repository and refresh the checkpoint.");
            return output;
        }
        catch (Win32Exception) { throw AtlasProblem.Invalid(GitRuntime.Unavailable); }
    }

    internal sealed record Entry(string Oid, string Content);
    internal bool HasManifest => working && Store.IsDirectory(Path.Join(path, ".atlas")) &&
        Store.IsFile(Path.Join(path, ".atlas", "atlas.json"));

    public void Initialize()
    {
        if (working)
        {
            GitBinding.ValidateRoot(path);
            FolderBookmarks.CheckHistoryRoot(path);
            if (HasManifest) new Store(path).CheckManifest();
            return;
        }
        Directory.CreateDirectory(path);
        if (!File.Exists(Path.Join(path, "HEAD")))
            Run(null, "init", "--bare", "--initial-branch=main", "--template=", "--object-format=sha1");
    }

    public Dictionary<string,string> Branches()
    {
        Initialize();
        var refs = new Dictionary<string,string>();
        if (!working || HasManifest)
        {
            var prefix = Prefix;
            foreach (var line in Run(null, "for-each-ref", "--format=%(refname) %(objectname)", prefix)
                         .Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = line.TrimEnd().Split(' ');
                refs.Add(fields[0][prefix.Length..], fields[1]);
            }
        }
        refs.TryAdd("main", Empty);
        return refs;
    }

    // A selected checkpoint never imports the donor's grants, Git configuration or working files.
    public void FetchPinned(string source, string pin)
    {
        if (!IsOid(pin)) throw AtlasProblem.Invalid("Use a complete ATLAS checkpoint ID.");
        Initialize();
        Run(null, "fetch", "--depth=1", "--no-tags", "--no-recurse-submodules", "--no-write-fetch-head", "--",
            source, pin + ":refs/heads/main");
    }

    public void Fetch(string source)
    {
        // Import a standard clone or exported tool checkpoints. Never update source branches.
        var donor = new FolderJournal(source, GitBinding.HasGitMarker(source));
        var own = donor.Branches();
        var prefix = own["main"] != Empty ? donor.Prefix : "refs/heads/";
        Run(null, "fetch", "--no-tags", "--no-recurse-submodules", "--no-write-fetch-head", "--",
            source, prefix + "*:" + Prefix + "*");
    }

    public string[] History(string head, int offset, int count) => head == Empty ? [] :
        Run(null, "rev-list", $"--skip={offset}", $"--max-count={count}", "--parents", head)
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public bool Contains(string head, string id) => head == id || (head != Empty && IsOid(id)
        && Run(null, "rev-list", head).Split('\n', StringSplitOptions.TrimEntries).Contains(id));

    public void Publish(string branch, string head, string next) =>
        Run(null, "update-ref", Ref(branch), next, head == Empty ? Zero : head);

    internal string Subject(string head) =>
        Run(null, "log", "-1", "--format=%s", "--no-notes", "--no-show-signature", head).Trim();

    public Dictionary<string,Entry> Read(string head)
    {
        if (head == Empty) return [];
        if (!IsOid(head)) throw AtlasProblem.Invalid("Invalid checkpoint ID.");
        if (Run(null, "ls-tree", "--full-tree", head, "--", ".atlas").Length == 0) throw AtlasProblem.Invalid("This pin has no .atlas folder.");
        var files = new Dictionary<string,string>();
        long size = 0;
        foreach (var line in Run(null, "ls-tree", "--full-tree", "-rl", head + ":.atlas").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5) throw AtlasProblem.Invalid("Invalid checkpoint tree.");
            var name = parts[4];
            if (name is not ("checkpoint.json" or "atlas.json") && !name.StartsWith("specialists/") &&
                !name.StartsWith("records/") && !name.StartsWith("dependencies/")) continue;
            if (parts is not ["100644", "blob", var oid, var length, _] || !IsOid(oid)
                || !long.TryParse(length, out var bytes) || bytes < 1 || (size += bytes) > MaxBytes
                || !files.TryAdd(name, oid)) throw AtlasProblem.Invalid("Invalid or oversized expertise tree.");
        }
        if (!files.ContainsKey("atlas.json")) throw AtlasProblem.Invalid("Missing ATLAS manifest.");
        var data = Utf8.GetBytes(Run(string.Join('\n', files.Values) + "\n", "cat-file", "--batch"));
        var result = new Dictionary<string,Entry>();
        var pos = 0;
        foreach (var (name, oid) in files)
        {
            int end = Array.IndexOf(data, (byte)'\n', pos);
            if (end < 0 || Utf8.GetString(data, pos, end - pos).Split(' ') is not [var actual, "blob", var len]
                || actual != oid || !int.TryParse(len, out var count) || count > data.Length - end - 2)
                throw AtlasProblem.Invalid("Incomplete expertise repository.");
            result[name] = new(oid, Utf8.GetString(data, end + 1, count));
            pos = end + count + 2;
        }
        return result;
    }

    public string Write(string head, string summary, Dictionary<string,Entry> previous,
        Dictionary<string,string> files)
    {
        var groups = new Dictionary<string, StringBuilder>();
        var tree = new StringBuilder();
        int size = 0;
        foreach (var (name, text) in files.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if ((size += Utf8.GetByteCount(text)) > MaxBytes)
                throw AtlasProblem.Invalid("Expertise snapshot exceeds 32 MiB.");
            var id = previous.TryGetValue(name, out var entry) && entry.Content == text
                ? entry.Oid : Run(text, "hash-object", "-w", "--stdin").Trim();
            var pieces = name.Split('/');
            if (pieces.Length > 1) groups.TryAdd(pieces[0], new());
            (pieces.Length == 1 ? tree : groups[pieces[0]]).Append($"100644 blob {id}\t{pieces[^1]}\n");
        }
        foreach (var (folder, entries) in groups)
            tree.Append($"040000 tree {Run(entries.ToString(), "mktree").Trim()}\t{folder}\n");
        var store = Run(tree.ToString(), "mktree").Trim();
        var root = Run($"040000 tree {store}\t.atlas\n", "mktree").Trim();
        return head == Empty ? Run(summary + "\n", "commit-tree", root).Trim()
            : Run(summary + "\n", "commit-tree", root, "-p", head).Trim();
    }
}
