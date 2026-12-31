namespace Atlas.Portable;

public sealed record Initialization(string History, string? InitialCommit, string? Warning = null);

public sealed partial class GitHistory
{
    private static bool HasMarker(string folder)
    {
        try
        {
            if (File.GetAttributes(Path.Join(folder, ".git")).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Refusing a symbolic link at .git.");
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    // Git resolves linked worktrees, submodules and folders inside a checkout.
    // Refuse to fall through a broken .git marker to a more distant parent.
    private bool HasWorkTree()
    {
        var atlas = Path.Join(root, ".atlas");
        if (HasMarker(atlas) || HasMarker(Path.Join(atlas, "records")) ||
            HasMarker(Path.Join(atlas, "specialists")) || HasMarker(Path.Join(atlas, "dependencies")))
            throw new InvalidDataException("Nested Git history inside .atlas would hide records from the store history.");
        var (exit, output) = TryRun(root, null, "rev-parse", "--is-inside-work-tree", "--show-prefix");
        var inTree = exit == 0 && output.ReplaceLineEndings("\n").StartsWith("true\n", StringComparison.Ordinal);
        int depth = 0;
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent, depth++)
        {
            if (!HasMarker(dir.FullName)) continue;
            // Some workspaces have empty .git placeholders above the selected
            // folder. Never overwrite one or ignore a nonempty broken marker.
            var marker = Path.Join(dir.FullName, ".git");
            if (exit == 128 && depth > 0 && Directory.Exists(marker) &&
                !Directory.EnumerateFileSystemEntries(marker).Any()) continue;
            if (inTree && output.Count(c => c == '/') == depth) return true;
            throw new InvalidDataException("Cannot use the nearest .git entry. Check the working tree and permissions.");
        }
        if (inTree) return true;
        if (exit == 128) return false;
        throw new InvalidDataException("Cannot use this Git history. Choose a working folder and check Git access.");
    }

    private string? VisibilityWarning(IReadOnlyList<string> companions)
    {
        // Probe the manifest and a prospective record without staging anything
        // or changing user-owned ignore rules.
        var (exit, _) = TryRun(root, null,
            ["check-ignore", "--", ".atlas/atlas.json", ".atlas/README.md", ".atlas/records/example.md", .. companions]);
        return exit switch
        {
            1 => null,
            0 => "Git ignore rules may exclude ATLAS files or project instructions. Check your rules before committing expertise.",
            _ => "Could not check Git ignore rules. Verify that your ATLAS files can be tracked."
        };
    }

    internal Initialization Initialize(IReadOnlyDictionary<string, string> baseline, IReadOnlyList<string> companions, Action writeStore)
    {
        if (HasWorkTree())
        {
            if (TryRun(root, null, "rev-parse", "--verify", "--quiet", "--end-of-options", "HEAD^{commit}").ExitCode != 0 &&
                !IsUnborn())
                throw new InvalidDataException("Cannot read Git HEAD. Check the current branch and its commit.");
            writeStore();
            return new("reused", null, VisibilityWarning(companions));
        }

        // Build the initial commit in isolation. No existing files, index, local
        // attributes, filters or hook templates participate in the bootstrap.
        // Move the completed .git directory into place on the same volume.
        var temp = Path.Join(root, ".atlas-init-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Run(temp, null, "init", "--quiet", "--template=", "--initial-branch=main", ".");
            Directory.CreateDirectory(Path.Join(temp, ".atlas"));
            foreach (var (name, text) in baseline)
                Store.Publish(Path.Join(temp, ".atlas", name), text);
            var attr = "core.attributesFile=" + (OperatingSystem.IsWindows() ? "NUL" : "/dev/null");
            Run(temp, null, ["-c", attr, "add", "--force", "--", .. baseline.Keys.Select(name => ".atlas/" + name)]);
            Run(temp, null, "-c", attr, "-c", "user.name=ATLAS", "-c", "user.email=atlas@localhost",
                "commit", "--quiet", "--no-gpg-sign", "-m", "Initialize ATLAS expertise");
            var commit = Run(temp, null, "rev-parse", "--verify", "HEAD").Trim();
            RequireCommitId(commit);
            writeStore();
            Directory.Move(Path.Join(temp, ".git"), Path.Join(root, ".git"));
            const string privacy = "Review untracked files and ignore private settings before staging.";
            var warning = VisibilityWarning(companions);
            return new("created", commit, warning == null ? privacy : $"{warning} {privacy}");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }
}
