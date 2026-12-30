using Atlas.Portable;
#if ATLAS_ADAPTERS
using System.Runtime.CompilerServices;
using Atlas.Adapters.Git;
using Atlas.Adapters.Trx;
#endif

// Only command-line arguments may enable integrations. A store, a host event or
// the contents of the surrounding folder cannot opt a user into an adapter.
internal sealed record Adapters(IHistoryAdapter? History = null, ISourceAdapter? Sources = null,
    Action? PreparePending = null, Action? Initialize = null, string Command = "atlas")
{
    // A null result means the adapter completed the command itself.
    internal static Adapters? Select(string root, ref string[] argv, Action<object> print)
    {
#if ATLAS_ADAPTERS
        if (argv is ["git", .. var args])
        {
            argv = args;
            return Git(root, args, print);
        }
        if (argv is ["trx", "observe", var id, var file])
        {
            print(Import(root, id, file));
            return null;
        }
#endif
        return new();
    }

#if ATLAS_ADAPTERS
    // Resolve each integration's assembly only when the selected command needs it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Signal Import(string root, string id, string file) => new TrxAdapter(root).Observe(id, file);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Adapters? Git(string root, string[] args, Action<object> print)
    {
        var git = new GitAdapter(root);
        switch (args)
        {
            case ["install-hook"]:
                git.InstallHook();
                print(new { hook = ".git/hooks/post-commit", requires = "Default Git hook directory and atlas on PATH" });
                return null;
            case ["observe", "commit"]:
                print(git.ObserveCommit());
                return null;
            default:
                return new(git, git, git.ProtectPending, git.Initialize, "atlas git");
        }
    }
#endif

    internal static void Help()
    {
#if ATLAS_ADAPTERS
        Console.WriteLine("""

            Optional adapters (explicit per invocation)
            git COMMAND                              check linked sources and apply repository search rules
            git history ID | git install-hook | git observe commit
            git context|search|inspect|audit|verify ... --at REV
            trx observe ID FILE                      import test counts
            """);
#endif
    }
}
