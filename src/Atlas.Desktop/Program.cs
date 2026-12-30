using System.Runtime.InteropServices;
using Atlas.Api.Hosting;
using Frame;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;

internal static class Program
{
    private const string AppId = "UnassertedLabs.Atlas.Desktop";

    [STAThread]
    public static int Main(string[] args)
    {
        try { return Start(args); }
        catch (Exception error)
        {
            DesktopLog.Write(AppId, DesktopEvent.StartupFailed);
            if (args.Contains("--background") || args.Contains("--window")) return 1;
            // Never echo user paths, command lines, credentials or server exceptions.
            var message = error is PlatformNotSupportedException or DllNotFoundException
                ? "Check the system WebView and native runtime requirements in the desktop guide."
                : "ATLAS could not start. Check the installation, data directory and local port.";
            if (OperatingSystem.IsWindows() && !args.Contains("--smoke-test"))
                MessageBoxW(0, message, "ATLAS", 0x10);
            else
            {
                Console.Error.WriteLine($"{message} ({error.GetType().Name})");
                if (args.Contains("--smoke-test"))
                    for (Exception? e = error; e != null; e = e.InnerException)
                        Console.Error.WriteLine($"Smoke failure {e.GetType().Name} in {e.TargetSite?.DeclaringType?.Name}.{e.TargetSite?.Name}");
            }
            return 1;
        }
    }

    private static int Start(string[] args)
    {
        if (args is ["--window"])
        {
            // The owner supplies only the bound port, never a URL or a project path.
            if (!Console.IsInputRedirected || !ushort.TryParse(Console.ReadLine(), out var port) || port == 0)
                return 1;
            var origin = new Uri($"http://127.0.0.1:{port}/");
            var quit = false;
            var code = FrameDesktop.Create("ATLAS", notifications: true).Run(ui =>
                DesktopSession.WatchOwner(ui, Open(ui, origin, false, () => quit = true, () => false)));
            return quit ? DesktopSession.QuitRequested : code;
        }

        var smoke = args.Contains("--smoke-test");
        var background = args.Contains("--background");
        var launch = LocalLaunchOptions.Parse(args.Where(a => a is not ("--smoke-test" or "--background" or "--desktop")).ToArray());
        if (launch.FrameworkArguments.Length != 0 || launch.DesktopHost || launch.ShowHelp || launch.Service)
            throw new ArgumentException("Desktop accepts --desktop, --background, --data-dir and --port.");
        using var session = smoke ? null : DesktopSession.Acquire(AppId, background);
        if (!smoke && session == null) return 0;
        var app = smoke ? FrameDesktop.Create("ATLAS") : null;
        FrameWindow? main = null;
        using var primary = smoke ? SingleInstance.Acquire($"UnassertedLabs.Atlas.Smoke.{launch.Port}", () =>
            app!.Post(() => { if (main is { IsClosed: false }) main.Focus(); })) : null;
        if (smoke && primary == null) return 0;

        // No HTTP probe or arbitrary command line configuration can select the WebView origin.
        var web = AtlasHost.Build(launch with { Service = true, Standalone = true });
        web.Use(async (context, next) =>
        {
            context.Response.Headers.ContentSecurityPolicy =
                "default-src 'self'; script-src 'self'; frame-src 'none'; frame-ancestors 'none'; object-src 'none'; " +
                "base-uri 'none'; form-action 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' blob: data:";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            await next();
        });
        web.MapFrameScript();
        if (session != null)
        {
            try
            {
                web.StartAsync().GetAwaiter().GetResult();
                var origin = web.DesktopOrigin();
                session.Start("ATLAS", () => origin.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    web.Lifetime.StopApplication,
                    windowsIcon: OperatingSystem.IsWindows() ? File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "atlas.ico")) : null,
                    windowsLauncher: args.All(a => a is "--background" or "--desktop")
                        ? Path.Combine(AppContext.BaseDirectory, "AtlasDesktop.exe") : null);
                web.WaitForShutdownAsync().GetAwaiter().GetResult();
                return 0;
            }
            finally { web.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        }

        // Packaged smoke tests also connect a second process and exercise both documents.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var mounted = false;
        Console.Error.WriteLine("Owner elected and host built");
        var result = web.RunDesktop(app!, ui =>
        {
            Console.Error.WriteLine("WebView loop started");
            main = Open(ui, web.DesktopOrigin(), true, () => { }, () => !mounted && (mounted = true));
        }, deadline.Token);
        return !mounted || deadline.IsCancellationRequested ? 1 : result;
    }

    private static void TraceSmokeWindow(FrameWindow window, string name)
    {
        window.Ready += () => Console.Error.WriteLine($"{name} document loaded");
        // Keep FRAME's default close and nonzero exit on failure. Do not log URLs or native error text.
        window.Closed += () =>
        {
            if (window.LastFailure is { } failure)
                Console.Error.WriteLine($"{name} failed ({failure.Kind}, HTTP {failure.HttpStatusCode}, renderer {failure.TerminationReason})");
        };
    }

    private static FrameWindow Open(FrameApp ui, Uri origin, bool smoke, Action quit, Func<bool> firstMount)
    {
        var options = new WindowOptions("ATLAS", origin, 1320, 900)
        {
            MinWidth = 800, MinHeight = 560,
            Icon = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "atlas.ico" : "atlas.png"),
            AdditionalPaths = ["/index.html"],
            ExternalLink = link => SystemBrowser.TryOpen(link, uri => uri.Scheme == "https" && !uri.IsLoopback)
        };
        return ui.Open("main", options, w =>
        {
            if (smoke) TraceSmokeWindow(w, "Main");
            var zoom = 100;
            var full = false;
            string? SetZoom(int next) { w.SetZoom(zoom = Math.Clamp(next, 50, 200)); return null; }
            w.Bind("chooseFolder", () => w.Choose(Picker.Folder));
            FrameWindow? task = null;
            w.Closed += () => { if (task is { IsClosed: false }) task.Close(); };
            w.Bind("notify", () =>
            {
                if (!smoke) ui.Notify("Atlas", "Project knowledge changed. Open Checkpoints in Agent tools for details.");
                return "ok";
            });
            string? OpenTask()
            {
                if (task is { IsClosed: false }) { task.Focus(); return "busy"; }
                var channel = Guid.NewGuid().ToString("N");
                var focus = options with
                {
                    Title = "Atlas · Review evidence", Source = new Uri(origin, "/?focus=repair#" + channel),
                    Width = 560, Height = 470, MinWidth = 400, MinHeight = 320
                };
                task = ui.Open("repair", focus, f =>
                {
                    if (smoke) TraceSmokeWindow(f, "Review");
                    f.Bind("chooseFile", () => f.Choose(Picker.File));
                    f.Bind("closeTask", () => { ui.Post(f.Close); return null; });
                    f.Bind("mounted", () =>
                    {
                        if (smoke) ui.Post(() =>
                        {
                            f.Close();
                            Console.WriteLine("ATLAS_MOUNTED");
                            _ = Task.Run(() => { Console.ReadLine(); ui.Post(w.Close); });
                        });
                        return "ok";
                    });
                });
                return channel;
            }
            w.Bind("focusTask", OpenTask);
            w.Bind("openBrowser", () => SystemBrowser.TryOpen(origin, link => link == origin) ? "ok" : null);
            w.Bind("zoomIn", () => SetZoom(zoom + 10));
            w.Bind("zoomOut", () => SetZoom(zoom - 10));
            w.Bind("resetZoom", () => SetZoom(100));
            w.Bind("fullScreen", () => { w.FullScreen(full = !full); return null; });
            w.Bind("quit", () => { quit(); ui.Post(ui.Exit); return null; });
            w.Bind("mounted", () =>
            {
                if (smoke && firstMount())
                {
                    // A packaged smoke run succeeds only after both React documents mount.
                    ui.Post(() => OpenTask());
                }
                return "ok";
            });
        });
    }

    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
