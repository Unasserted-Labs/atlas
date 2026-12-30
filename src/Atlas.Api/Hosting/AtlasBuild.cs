using System.Reflection;

namespace Atlas.Api.Hosting;

public static class AtlasBuild
{
#if ATLAS_DESKTOP
    internal static string Resources => Path.Join(AppContext.BaseDirectory, "resources");
#else
    internal static string Resources => AppContext.BaseDirectory;
#endif

    // Desktop adapters are launched over stdio. They must never start the graphical entry point.
    internal static (string Executable, string[] Prefix) AdapterCommand()
    {
#if ATLAS_DESKTOP
        return (Path.Join(Resources, OperatingSystem.IsWindows() ? "Atlas.exe" : "Atlas"), []);
#else
        var executable = Environment.ProcessPath ?? throw AtlasProblem.Invalid("Cannot find the ATLAS executable.");
        return (executable, Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [Path.GetFullPath(Environment.GetCommandLineArgs()[0])] : []);
#endif
    }

    // The SDK includes the source revision in informational versions when the
    // executable is built from git, including standalone release artifacts.
    public static string Version { get; } = typeof(AtlasBuild).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(AtlasBuild).Assembly.GetName().Version?.ToString() ?? "unknown";
}
