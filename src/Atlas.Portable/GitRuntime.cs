using System.Diagnostics;

namespace Atlas.Portable;

/// <summary>Packaged builds only run the Git shipped alongside the service, never a project-local executable.</summary>
internal static class GitRuntime
{
#if ATLAS_PACKAGED
    // The packaged API compiles this shared file into the host. Desktop ships the same Git runtime.
#if ATLAS_DESKTOP
    private static readonly string Root = Path.Join(AppContext.BaseDirectory, "resources", "atlas-git");
#else
    private static readonly string Root = Path.Join(AppContext.BaseDirectory, "atlas-git");
#endif
    private static readonly bool Windows = OperatingSystem.IsWindows();
    private static readonly string Prefix = Windows ? Path.Join(Root, "ucrt64") : Root;
    private static string Executable => Windows ? Path.Join(Root, "cmd", "git.exe") : Path.Join(Root, "bin", "git");
    internal const string Unavailable = "The bundled Git runtime could not start. Extract the full ATLAS package including atlas-git.";
#else
    private static string Executable => "git";
    internal const string Unavailable = "This operation requires Git on PATH.";
#endif

    private static void Configure(ProcessStartInfo info)
    {
#if ATLAS_PACKAGED
        var helpers = Path.Join(Prefix, "libexec", "git-core");
        var paths = new List<string> { Path.GetDirectoryName(Executable)!, helpers, Path.Join(Prefix, "bin") };
        if (Windows)
        {
            paths.Add(Path.Join(Root, "usr", "bin"));
            paths.Add(Path.Join(Prefix, "usr", "bin"));
            paths.Add(Environment.SystemDirectory);
        }
        else info.Environment["PREFIX"] = Root;
        // Child process only. No registry, persisted PATH, or Git configuration changes.
        info.Environment["PATH"] = string.Join(Path.PathSeparator, paths.Distinct());
        info.Environment["GIT_EXEC_PATH"] = helpers;
        info.Environment["GIT_TEMPLATE_DIR"] = Path.Join(Prefix, "share", "git-core", "templates");
#endif
    }

    // Disable repository hooks, fsmonitor, network fetches and inherited Git overrides.
    internal static ProcessStartInfo Local(string cwd, string[] args)
    {
        var info = new ProcessStartInfo(Executable)
        {
            WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("ATLAS_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);
        Configure(info);
        var none = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        info.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        info.Environment["GIT_CONFIG_GLOBAL"] = none;
        info.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        info.Environment["GIT_ATTR_NOSYSTEM"] = "1";
        info.Environment["GIT_ALLOW_PROTOCOL"] = "";
        info.Environment["GIT_NO_LAZY_FETCH"] = "1";
        info.Environment["GIT_NO_REPLACE_OBJECTS"] = "1";
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var arg in new[] { "-c", "core.hooksPath=" + none, "-c", "core.fsmonitor=false" }.Concat(args))
            info.ArgumentList.Add(arg);
        return info;
    }
}
