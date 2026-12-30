using Atlas.Portable;

internal static class CommitHook
{
    // Opt-in only. Leave existing user and team hook managers untouched.
    public static void Install(string root)
    {
        _ = new Store(root).ReadAll();
        var git = Path.Join(root, ".git");
        if (!Store.IsDirectory(git))
            throw new InvalidDataException("Install at a primary Git checkout or add 'atlas-repo observe commit' to your existing hook.");
        var directory = Path.Join(git, "hooks");
        if (!Store.IsDirectory(directory)) Directory.CreateDirectory(directory);
        var path = Path.Join(directory, "post-commit");
        const string script = """
            #!/bin/sh
            # ATLAS reminder only. No staged files, prompts, diffs or network access.
            test -f .atlas/atlas.json || exit 0
            git diff-tree --root -r --quiet HEAD -- . ':(exclude).atlas' && exit 0
            atlas-repo observe commit >/dev/null || echo "ATLAS could not record this commit." >&2
            exit 0
            """;
        var bytes = System.Text.Encoding.UTF8.GetBytes(script.Replace("\r\n", "\n") + "\n");
        if (Store.IsFile(path))
        {
            if (!File.ReadAllBytes(path).SequenceEqual(bytes))
                throw new InvalidDataException("Existing post-commit hook preserved. Add 'atlas-repo observe commit' to it manually.");
        }
        else
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
        }
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
