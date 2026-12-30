using System.Text;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

/// <summary>Build only canonical ATLAS files in a new repository. Never copy the donor's objects or configuration.</summary>
internal sealed class MigrationWriter
{
    private readonly GitHistory git;
    private readonly FolderJournal checkpoints;
    private readonly Store store;
    private readonly Dictionary<string, string> blobs = [];
    private readonly string metadata;

    internal MigrationWriter(string stage)
    {
        git = new(stage);
        checkpoints = new(stage, working: true);
        git.GitRead("init", "--quiet", "--template=", "--initial-branch=main", ".");
        store = new(stage);
        store.Init(); // Reuse the unborn branch, without adding a synthetic ancestor.
        metadata = string.Concat(new[] { "atlas.json", "README.md", ".gitignore" }
            .Select(name => FileEntry(name, Store.ReadText(Path.Join(stage, ".atlas", name)))));
    }

    private string Write(string contents, params string[] args)
    {
        var oid = Encoding.ASCII.GetString(git.GitBytes(contents, args)).Trim();
        GitHistory.RequireCommitId(oid);
        return oid;
    }

    private string FileEntry(string name, string contents)
    {
        var digest = LibraryText.Hash(contents);
        if (!blobs.TryGetValue(digest, out var oid))
            blobs.Add(digest, oid = Write(contents, "hash-object", "-w", "--stdin"));
        return $"100644 blob {oid}\t{name}\n";
    }

    private string DirectoryEntry(string name, string contents) =>
        $"040000 tree {Write(contents, "mktree")}\t{name}\n";

    internal string Commit(MigrationSnapshot snapshot, IEnumerable<string> parents)
    {
        var records = string.Concat(snapshot.Lessons.Select(l => FileEntry(l.Id + ".md", Store.Render(l))));
        var specialists = string.Concat(snapshot.Specialists.Select(s => FileEntry(s.Id + ".json", Store.Render(s))));
        var atlas = metadata + FileEntry("checkpoint.json", snapshot.Metadata)
            + DirectoryEntry("records", records) + DirectoryEntry("specialists", specialists);
        var root = Write(DirectoryEntry(".atlas", atlas), "mktree");

        // Preserve parent order, role and checkpoint time without consulting the operator's Git identity.
        var seconds = new DateTimeOffset(snapshot.Created).ToUnixTimeSeconds();
        var identity = FormattableString.Invariant($"ATLAS {snapshot.Author} <atlas@localhost> {seconds} +0000");
        var commit = $"tree {root}\n" + string.Concat(parents.Select(p => $"parent {p}\n"))
            + $"author {identity}\ncommitter {identity}\n\n{snapshot.Summary}\n";
        var pin = Write(commit, "hash-object", "-w", "-t", "commit", "--stdin");
        // Require every historical tree to open with the shipping reader before publication.
        _ = git.ReadCatalogAt(pin, required: true);
        return pin;
    }

    internal void Checkout(Dictionary<string, string> branches, Dictionary<string, string> pins)
    {
        foreach (var (name, pin) in branches)
            git.GitRead("update-ref", "refs/heads/" + name, pins[pin]);
        git.GitRead("reset", "--hard", "--quiet", "HEAD");
        _ = store.ReadAll();
        // Make translated historic pins available on first connection. These refs point
        // at the very same commits as the new Git branches. They grant no access.
        foreach (var (name, pin) in branches)
            checkpoints.Publish(name, FolderJournal.Empty, pins[pin]);
        git.GitRead("fsck", "--no-dangling");
    }
}
