using System.Text.Json;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

/// <summary>One-time copy of local preview checkpoints into an independent bare Git repository.</summary>
internal static class CheckpointExport
{
    internal const string Help = """

        Atlas export-checkpoints --from <project folder> --to <new private directory>
        Use absolute paths. Copies all refs/atlas/ histories in the containing checkout to ordinary
        branches outside the project. Keep the original until you have verified the archive.
        """;

    internal const string MapFile = "atlas-checkpoints.json";
    internal sealed record Tip(string Source, string Branch, string Commit);

    internal static int Run(string[] args)
    {
        if (args is ["export-checkpoints", "--help" or "-h"]) { Console.WriteLine(Help); return 0; }
        try
        {
            if (args is not ["export-checkpoints", "--from", var from, "--to", var to] ||
                !Path.IsPathFullyQualified(from) || !Path.IsPathFullyQualified(to))
                throw new InvalidDataException(Help);
            var count = Export(from, to);
            Console.WriteLine($"Archived {count} checkpoint branches. See {MapFile} in the private archive.");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e is InvalidDataException or AtlasProblem ? e.Message :
                "Export failed. Check the local checkout, destination and permissions. Keep the original.");
            return 1;
        }
    }

    private static int Export(string from, string to)
    {
        var root = new DirectoryInfo(GitBinding.ValidateRoot(from));
        while (root != null && !GitBinding.HasGitMarker(root.FullName)) root = root.Parent;
        if (root == null) throw new InvalidDataException("Choose the original local Git checkout.");
        var common = GitBinding.Checkout(root.FullName).Common;
        var source = new GitHistory(root.FullName);
        if (Path.Exists(Path.Join(common, "info", "grafts")) ||
            source.GitRead("rev-parse", "--is-shallow-repository").Trim() != "false")
            throw new InvalidDataException("Export requires complete history without shallow boundaries or grafts.");

        var target = GitBinding.NewWorktreePath(to);
        var parent = Path.GetDirectoryName(target)!;
        for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
            if (GitBinding.HasGitMarker(dir.FullName) || Path.Exists(Path.Join(dir.FullName, ".atlas")) ||
                File.Exists(Path.Join(dir.FullName, "HEAD")) && Directory.Exists(Path.Join(dir.FullName, "objects")))
                throw new InvalidDataException("Choose a private destination outside Git repositories and ATLAS stores.");

        // Git can silently skip dangling filesystem links even during fsck.
        var refs = Path.Join(common, "refs");
        var legacy = Path.Join(refs, "atlas");
        if (Store.IsDirectory(refs) && Store.IsDirectory(legacy))
            RejectLinkedRefs(new DirectoryInfo(legacy));
        // for-each-ref alone can silently skip a damaged loose ref.
        source.GitRead("fsck", "--connectivity-only", "--no-dangling", "--no-reflogs");
        var tips = Tips(source);
        if (tips.Length == 0) throw new InvalidDataException("This checkout has no local refs/atlas/ checkpoints.");
        var stage = Path.Join(parent, ".atlas-export-" + Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(stage);
        else Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            var archive = new GitHistory(stage);
            var format = source.GitRead("rev-parse", "--show-object-format").Trim();
            archive.GitRead("init", "--bare", "--template=", "--initial-branch=" + tips[0].Branch, "--object-format=" + format);
            // pack-objects writes temporary files in its current repository. Run in the
            // private staging area so even a read-only checkout can be rescued. Detach
            // the source before verifying that every reachable object was copied.
            var alternate = Path.Join(stage, "objects", "info", "alternates");
            var objects = Path.Join(common, "objects").Replace(Path.DirectorySeparatorChar, '/');
            if (objects.Any(char.IsControl)) throw new InvalidDataException("Invalid Git object directory.");
            File.WriteAllText(alternate, objects + "\n");
            archive.GitBytes(string.Concat(tips.Select(t => t.Commit + "\n")), "pack-objects", "--revs",
                Path.Join(stage, "objects", "pack", "pack"));
            File.Delete(alternate);
            archive.GitBytes(string.Concat(tips.Select(t => $"create refs/heads/{t.Branch} {t.Commit}\n")), "update-ref", "--stdin");
            archive.GitRead("fsck", "--full", "--no-dangling");
            var actual = archive.GitRead("for-each-ref", "--format=%(refname) %(objectname)").Split('\n',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (!actual.SequenceEqual(tips.Select(t => $"refs/heads/{t.Branch} {t.Commit}")) || !tips.SequenceEqual(Tips(source)))
                throw new InvalidDataException("Checkpoint refs changed or did not verify. Stop other writers and retry.");
            AtlasData.WritePrivate(Path.Join(stage, MapFile), JsonSerializer.Serialize(tips, JsonSerializerOptions.Web));
            Directory.Move(stage, target);
            return tips.Length;
        }
        finally
        {
            if (Directory.Exists(stage))
            {
                if (OperatingSystem.IsWindows())
                    foreach (var file in new DirectoryInfo(stage).EnumerateFiles("*", SearchOption.AllDirectories))
                        if (file.IsReadOnly) file.IsReadOnly = false;
                Directory.Delete(stage, recursive: true);
            }
        }
    }

    private static void RejectLinkedRefs(DirectoryInfo folder)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Cannot export linked checkpoint refs. Keep the original checkout.");
            if (entry is DirectoryInfo child) RejectLinkedRefs(child);
        }
    }

    private static Tip[] Tips(GitHistory source) =>
        source.GitRead("for-each-ref", "--format=%(refname) %(objecttype) %(objectname)", "refs/atlas/")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select((row, i) => row.Split(' ') is [var name, "commit", var oid] && GitHistory.IsCommitId(oid)
                ? new Tip(name, $"checkpoint-{i + 1:D6}", oid)
                : throw new InvalidDataException("A checkpoint ref does not point to a commit. Keep the original checkout."))
            .ToArray();
}
