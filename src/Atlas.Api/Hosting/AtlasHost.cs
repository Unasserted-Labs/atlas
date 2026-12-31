using System.Text.Json.Serialization;
using Atlas.Api.Continuity;

namespace Atlas.Api.Hosting;

/// <summary>Build the local folder UI and its API. The caller owns host lifetime.</summary>
public static class AtlasHost
{
    public static WebApplication Build(LocalLaunchOptions launch)
    {
#if ATLAS_PACKAGED
        // Launching from a project must never load its appsettings into ATLAS.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = launch.FrameworkArguments,
            ContentRootPath = AppContext.BaseDirectory
        });
#if ATLAS_DESKTOP
        builder.Logging.ClearProviders();
#endif
#else
        var builder = WebApplication.CreateBuilder(launch.FrameworkArguments);
#endif
        builder.ConfigureLocalHost(launch);
        // Avoid silently turning a lesson with obsolete or misspelled fields into live guidance.
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 512 * 1024);
        builder.Services.AddSingleton<AtlasData>();
        builder.Services.AddSingleton<FolderBookmarks>();
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            try
            {
                if (context.Connection.RemoteIpAddress is { } ip && !System.Net.IPAddress.IsLoopback(ip))
                    throw new AtlasProblem(403, "Local access required", "ATLAS only accepts local requests.");
                if (context.Request.Path.StartsWithSegments("/api")) context.Response.Headers.CacheControl = "no-store";
                if (context.Request.Headers.ContainsKey("Authorization"))
                    throw new AtlasProblem(403, "Authorization denied", "The local UI does not accept authorization headers.");
                if (context.Request.Path.StartsWithSegments("/api") && context.Request.Method is not ("GET" or "HEAD" or "OPTIONS"))
                {
                    var contentType = context.Request.ContentType?.Split(';')[0].Trim();
                    if (!string.Equals(contentType, "application/json", StringComparison.OrdinalIgnoreCase))
                        throw new AtlasProblem(415, "JSON required", "Send mutations with Content-Type: application/json.");
                    var origin = context.Request.Headers.Origin.ToString();
                    var self = $"{context.Request.Scheme}://{context.Request.Host}";
                    var allowed = app.Configuration.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [];
                    if ((!string.IsNullOrEmpty(origin) && origin != self && !allowed.Contains(origin, StringComparer.OrdinalIgnoreCase)) || context.Request.Headers["Sec-Fetch-Site"] == "cross-site")
                        throw new AtlasProblem(403, "Origin rejected", "ATLAS only accepts changes from its configured UI origin.");
                }
                await next();
            }
            catch (AtlasProblem error)
            {
                if (!context.Response.HasStarted)
                    await Results.Problem(statusCode: error.Status, title: error.Title, detail: error.Message).ExecuteAsync(context);
            }
            catch (BadHttpRequestException error)
            {
                if (!context.Response.HasStarted)
                    await Results.Problem(statusCode: error.StatusCode, title: "Invalid request", detail: "The request body or parameters are invalid.").ExecuteAsync(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Exception error)
            {
                app.Logger.LogError("Request failed with {ExceptionType}. Details suppressed to keep project data out of logs.", error.GetType().Name);
                if (!context.Response.HasStarted)
                    await Results.Problem(statusCode: 500, title: "Request failed", detail: "The application could not complete this request. Check the server configuration and try again.").ExecuteAsync(context);
            }
        });

        app.MapGet("/health", () => Results.Ok());
        app.MapFolders();
        app.MapGet("/api/migrations", (AtlasData data) => MigrationCommand.Sources(data));
        app.MapEmbeddedUi(launch);
        return app;
    }
}
