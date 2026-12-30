using Atlas.Portable;

namespace Atlas.Adapters.Git;

public sealed partial class GitAdapter
{
    public Signal ObserveCommit()
    {
        new Store(root).CheckManifest();
        var hash = history.Resolve("HEAD");
        return new Events(root).Observe("commit", hash);
    }

    // Opt-in only. Leave existing user and team hook managers untouched.
    public void InstallHook()
    {
        _ = new Store(root).ReadAll();
        var git = Path.Join(root, ".git");
        if (!Store.IsDirectory(git))
            throw new InvalidDataException("Install at a primary Git checkout or add 'atlas git observe commit' to your existing hook.");
        var directory = Path.Join(git, "hooks");
        if (!Store.IsDirectory(directory)) Directory.CreateDirectory(directory);
        var path = Path.Join(directory, "post-commit");
        const string script = """
            #!/bin/sh
            # ATLAS reminder only. No staged files, prompts, diffs or network access.
            test -f .atlas/atlas.json || exit 0
            git diff-tree --root -r --quiet HEAD -- . ':(exclude).atlas' && exit 0
            atlas git observe commit >/dev/null || echo "ATLAS could not record this commit." >&2
            exit 0
            """;
        var current = script.Replace("\r\n", "\n") + "\n";
        bool Matches(string contents) => new FileInfo(path).Length == Utf8.GetByteCount(contents) &&
            File.ReadAllBytes(path).SequenceEqual(Utf8.GetBytes(contents));

        if (!Store.IsFile(path)) Store.Publish(path, current);
        else if (!Matches(current))
        {
            // Recheck the exact previous generated script immediately before replacing it.
            var previous = current.Replace("atlas git observe commit", "atlas-repo observe commit");
            Store.Publish(path, current, () =>
            {
                if (!Store.IsFile(path) || !Matches(previous))
                    throw new InvalidDataException("Existing post-commit hook preserved. Add 'atlas git observe commit' to it manually.");
            });
        }
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
