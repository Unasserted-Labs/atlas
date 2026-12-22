using System.Runtime.InteropServices;
using Atlas.Api.Hosting;
using Frame;
using Microsoft.AspNetCore.Builder;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        try { return Start(args); }
        catch (Exception error)
        {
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
        var smoke = args.Contains("--smoke-test");
        var launch = LocalLaunchOptions.Parse(args.Where(a => a != "--smoke-test").ToArray());
        if (launch.FrameworkArguments.Length != 0 || launch.DesktopHost || launch.ShowHelp || launch.Service)
            throw new ArgumentException("Desktop accepts --data-dir and --port.");
        var app = new FrameApp(new SystemWebView("ATLAS", notifications: !smoke));
        FrameWindow? main = null;
        using var primary = SingleInstance.Acquire(smoke ? $"UnassertedLabs.Atlas.Smoke.{launch.Port}" : "UnassertedLabs.Atlas.Desktop", () =>
            app.Post(() => { if (main is { IsClosed: false }) main.Focus(); }));
        if (primary is null) return 0;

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
        using var deadline = new CancellationTokenSource();
        if (smoke) deadline.CancelAfter(TimeSpan.FromSeconds(75));
        var mounted = false;
        if (smoke) Console.Error.WriteLine("Owner elected and host built");
        var result = web.RunDesktop(app, ui =>
        {
            var origin = web.DesktopOrigin();
            if (smoke) Console.Error.WriteLine("WebView loop started");
            var options = new WindowOptions("ATLAS", origin, 1320, 900)
            {
                MinWidth = 800, MinHeight = 560,
                Icon = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "atlas.ico" : "atlas.png"),
                AdditionalPaths = ["/index.html"],
                ExternalLink = link => SystemBrowser.TryOpen(link, uri => uri.Scheme == "https" && !uri.IsLoopback)
            };
            main = ui.Open("main", options, w =>
            {
                if (smoke) w.Ready += () => Console.Error.WriteLine("Local document loaded");
                var zoom = 100;
                var full = false;
                string? SetZoom(int next) { w.SetZoom(zoom = Math.Clamp(next, 50, 200)); return null; }
                w.Bind("chooseFolder", () => w.Choose(Picker.Folder));
                FrameWindow? task = null;
                w.Closed += () => { if (task is { IsClosed: false }) task.Close(); };
                w.Bind("notify", () =>
                {
                    if (!smoke) ui.Notify("Atlas", "Project knowledge changed. Open Timeline for details.");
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
                w.Bind("quit", () => { ui.Post(ui.Exit); return null; });
                w.Bind("mounted", () =>
                {
                    if (smoke && !mounted)
                    {
                        // A packaged smoke run succeeds only after both React documents mount.
                        ui.Post(() => OpenTask());
                    }
                    mounted = true;
                    return "ok";
                });
            });
        }, deadline.Token);
        return smoke && (!mounted || deadline.IsCancellationRequested) ? 1 : result;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint window, string text, string caption, uint type);
}
