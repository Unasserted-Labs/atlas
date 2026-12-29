using Frame;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

static void Assert(bool ok, string message)
{
    if (!ok) throw new Exception("FAILED " + message);
    Console.WriteLine("PASS " + message);
}

Assert(File.ReadAllText(Path.Join(AppContext.BaseDirectory, "frame.js")) == FrameScript.Source,
    "FrameCopyBridge matches embedded client");
var web = WebApplication.CreateBuilder().Build();
web.MapFrameScript();
Assert(((IEndpointRouteBuilder)web).DataSources.SelectMany(d => d.Endpoints)
    .OfType<RouteEndpoint>().Single().RoutePattern.RawText == "/frame.js", "MapFrameScript mapped");
web.DisposeAsync().AsTask().GetAwaiter().GetResult();

static bool Rejects(string value)
{
    try { JsonSerializer.Deserialize(value, Exact.Default.QueryModel); }
    catch (JsonException) { return true; }
    return false;
}
const string extra = """{"query":"status","limit":5,"unknown":12}""";
const string missing = """{"query":"status"}""";
Assert(Rejects(extra) && Rejects(missing)
    && JsonSerializer.Deserialize(extra, Tolerant.Default.QueryModel)!.Limit == 5
    && JsonSerializer.Deserialize(missing, Tolerant.Default.QueryModel)!.Limit == 0, "strict rejects, ordinary defaults");
var file = Path.Combine(AppContext.BaseDirectory, "index.html");
File.WriteAllText(file, "<!doctype html><title>FRAME check</title>");
var opt = new WindowOptions("FRAME", new(file)) {
    OnClose = CloseBehavior.Adaptive, FrontendTimeout = TimeSpan.FromSeconds(2)
};
Assert(opt.Storage == WebStorage.Ephemeral && opt.StartupTimeout == TimeSpan.FromMinutes(1),
    "default storage and timeout");
var app = FrameDesktop.Create("FRAME checks");
bool mounted = false, loaded = false, drained = false, veto = true;
app.BridgeError += e => Console.WriteLine($"Command {e.Command} failed during {e.Stage} ({e.Exception?.GetType().Name})");
app.ShutdownTimeout = TimeSpan.FromSeconds(1);
var code = app.Run(ui => {
    ui.OnShutdown(deadline => {
        drained = !ui.CheckAccess && !deadline.IsCancellationRequested;
        return ValueTask.CompletedTask;
    });
    var w = ui.Open("main", opt, window => {
        window.Ready += () => loaded = true;
        window.Closing += (_, request) => { request.Cancel = veto; };
        window.Bind("mounted", () => {
            window.MarkFrontendReady();
            mounted = true;
            return "ok";
        });
        window.Bind("pick", () => window.ChooseSaveFile("reader.txt") == null ? null : "selected");
        window.BindAsync("search", Exact.Default.QueryModel, Exact.Default.Boolean,
            (query, token) => ValueTask.FromResult(!token.IsCancellationRequested && query.Limit > 0));
    });
    Assert(loaded && mounted, "document Ready and MarkFrontendReady");
    w.Dismiss();
    Assert(!w.IsRetained && !w.IsClosed, "synchronous veto");
    veto = false;
    w.Dismiss();
    Assert(w.IsRetained && !w.IsClosed, "adaptive Dismiss retains");
    w.Close();
    Assert(w.IsClosed, "Close destroys");
});
Assert(code == 0 && drained && !app.ShutdownTimedOut, "OnShutdown drains after loop");

var backend = new ResumeProbe();
new FrameApp(backend, true).Run(ui => {
    var w = ui.Open("test", opt, window => window.Bind("mounted", () => "ok"));
    w.Dismiss();
    Assert(w.IsRetained && backend.Suspended && !backend.Visible, "dismiss hides and suspends");
    w.Focus();
    Assert(!w.IsRetained && !w.IsClosed && backend.Visible && backend.Focused && !backend.Suspended, "focus cancels retention");
    using var message = JsonDocument.Parse(backend.LastMessage);
    Assert(message.RootElement.GetProperty("resumed").GetBoolean(), "bridge resume signaled");
    w.Close();
});

record QueryModel(string Query, int Limit);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(QueryModel))]
[JsonSerializable(typeof(bool))]
internal partial class Exact : JsonSerializerContext;
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(QueryModel))]
internal partial class Tolerant : JsonSerializerContext;

// Exercise signatures without opening any desktop, tray or renderer sessions.
static class CompileOnly
{
    public static TrayMenuItem Native(Action open) => new("Open", open)
    {
        Flyout = () => new TrayFlyout("Reader", "Ready", new TrayMenuItem("Open", open))
    };
    public static TrayMenuItem Html(FrameApp app, WindowOptions options) => new("Open", () => {})
    {
        OnFlyoutClick = icon => app.Post(() => app.ToggleFlyout("tray", options with {
            FlyoutAnchor = icon.Bounds, Storage = WebStorage.Persistent
        }))
    };
    public static async Task Quit(DesktopSession session, bool force)
    {
        if (force || await session.RequestQuitAsync()) session.Dispose();
    }
    public static void Watch(FrameApp ui, FrameWindow window)
    {
        DesktopSession.WatchOwner(ui, window);
        ui.Exit();
    }
}
