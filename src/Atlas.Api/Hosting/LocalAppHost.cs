using System.Diagnostics;
using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.StaticFiles;

namespace Atlas.Api.Hosting;

public sealed record LocalLaunchOptions(string[] FrameworkArguments, bool Standalone, bool Service, int Port, string? DataDirectory, bool ShowHelp)
{
    public static LocalLaunchOptions Parse(string[] arguments)
    {
        var remaining = new List<string>(); var standalone = LocalAppHost.HasEmbeddedUi;
        var service = false; var port = 5188; string? data = null; var help = false;
        for (var i = 0; i < arguments.Length; i++)
        {
            switch (arguments[i])
            {
                case "--service": case "--no-browser": service = true; standalone = true; break;
                case "--standalone": standalone = true; break;
                case "--port":
                    if (++i >= arguments.Length || !int.TryParse(arguments[i], out port) || port is < 1 or > 65535)
                        throw new ArgumentException("--port requires a TCP port between 1 and 65535.");
                    standalone = true; break;
                case "--data-dir":
                    if (++i >= arguments.Length || string.IsNullOrWhiteSpace(arguments[i])) throw new ArgumentException("--data-dir requires a directory path.");
                    data = Path.GetFullPath(arguments[i]); standalone = true; break;
                case "--help": case "-h": help = true; break;
#if !ATLAS_PACKAGED
                // Source builds also accept ASP.NET development and test host options.
                case "--urls" when i + 1 < arguments.Length && !arguments[i + 1].StartsWith('-'):
                    remaining.Add(arguments[i]); remaining.Add(arguments[++i]); break;
                case string option when option.Split('=', 2) is
                    ["--urls" or "--applicationName" or "--environment" or "--contentRoot" or "--Atlas" or "--Atlas:DataPath", _]:
                    remaining.Add(option); break;
#endif
                default: throw new ArgumentException("Unknown or incomplete option. Run Atlas --help for usage.");
            }
        }
        return new(remaining.ToArray(), standalone, service, port, data, help);
    }
}

/// <summary>Packaged local hosting; Development uses the same API behind Vite.</summary>
public static class LocalAppHost
{
    private const string ResourcePrefix = "AtlasUi/";
    private static Assembly Assembly => typeof(LocalAppHost).Assembly;
    public static bool HasEmbeddedUi => Assembly.GetManifestResourceInfo(ResourcePrefix + "index.html") is not null;
    public const string Help = """
        ATLAS — Version control for project expertise

        Atlas                        Open the local UI in your browser.
        Atlas --service               Run without opening a browser.
        Atlas --port 5188             Choose the local UI port.
        Atlas --data-dir <directory>  Store private state under <directory>/expertise.

        The UI listens on 127.0.0.1. Open a folder containing .atlas to begin.
        """;

    public static void ConfigureLocalHost(this WebApplicationBuilder builder, LocalLaunchOptions options)
    {
        if (!options.Standalone) return;
        if (options.DataDirectory is not null)
            builder.Configuration["Atlas:DataPath"] = options.DataDirectory;
        builder.Configuration["AllowedHosts"] = "localhost;127.0.0.1;[::1]";
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            // Configuration cannot add remote endpoints alongside the explicit loopback listener.
            kestrel.Configure(new ConfigurationBuilder().Build(), reloadOnChange: false);
            kestrel.Listen(IPAddress.Loopback, options.Port); kestrel.AddServerHeader = false;
        });
    }

    public static void MapEmbeddedUi(this WebApplication app, LocalLaunchOptions options)
    {
        if (!HasEmbeddedUi) return;
        var resources = Assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .ToDictionary(n => n[ResourcePrefix.Length..].Replace('\\', '/'), n => n, StringComparer.Ordinal);
#if ATLAS_DESKTOP
        // Keep the browser distribution unchanged. The native bridge must listen before the UI boots.
        using var reader = new StreamReader(Assembly.GetManifestResourceStream(resources["index.html"])!);
        var html = reader.ReadToEnd();
        var firstScript = html.IndexOf("<script", StringComparison.OrdinalIgnoreCase);
        if (firstScript < 0) throw new InvalidOperationException("The ATLAS application script is missing.");
        var desktopIndex = System.Text.Encoding.UTF8.GetBytes(html.Insert(firstScript, "<script src=\"/frame.js\"></script>"));
#endif
        var contentTypes = new FileExtensionContentTypeProvider();
        app.MapFallback("/{**path}", async context =>
        {
            if (context.Request.Method is not ("GET" or "HEAD") || context.Request.Path.StartsWithSegments("/api") ||
                context.Request.Path.StartsWithSegments("/auth"))
            { context.Response.StatusCode = 404; return; }
            var path = (context.Request.Path.Value ?? "/").TrimStart('/');
            if (!resources.TryGetValue(path, out var resource))
            {
                if (path.Length != 0) { context.Response.StatusCode = 404; return; }
                resource = resources["index.html"]; path = "index.html";
            }
            context.Response.ContentType = contentTypes.TryGetContentType(path, out var type) ? type : "application/octet-stream";
            context.Response.Headers.CacheControl = path == "index.html" ? "no-store" : "public,max-age=31536000,immutable";
            context.Response.Headers.XContentTypeOptions = "nosniff";
#if ATLAS_DESKTOP
            if (path == "index.html")
            {
                context.Response.ContentLength = desktopIndex.Length;
                if (context.Request.Method != "HEAD") await context.Response.Body.WriteAsync(desktopIndex, context.RequestAborted);
                return;
            }
#endif
            await using var stream = Assembly.GetManifestResourceStream(resource)!;
            context.Response.ContentLength = stream.Length;
            if (context.Request.Method != "HEAD") await stream.CopyToAsync(context.Response.Body, context.RequestAborted);
        });
        if (options.Standalone && !options.Service)
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                try { Process.Start(new ProcessStartInfo($"http://127.0.0.1:{options.Port}") { UseShellExecute = true }); }
                catch (Exception) { app.Logger.LogInformation("Open http://127.0.0.1:{Port} in your browser to use ATLAS.", options.Port); }
            });
    }
}
