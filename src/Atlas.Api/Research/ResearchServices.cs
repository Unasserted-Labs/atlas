namespace Atlas.Api.Research;

public class AtlasProblem(int status, string title, string detail) : Exception(detail)
{
    public int Status { get; } = status;
    public string Title { get; } = title;
    public static AtlasProblem NotFound(string what) => new(404, "Not found", $"{what} was not found.");
    public static AtlasProblem Invalid(string detail) => new(400, "Invalid request", detail);
    public static AtlasProblem Conflict(string detail) => new(409, "Action unavailable", detail);
}

public sealed class WorkRuntime(IConfiguration configuration) : IDisposable
{
    private static int Limit(IConfiguration config) => Math.Clamp(config.GetValue("Research:Concurrency", 2), 1, 8);
    public int Concurrency { get; } = Limit(configuration);
    public SemaphoreSlim Executions { get; } = new(Limit(configuration));
    public int TimeoutSeconds { get; } = Math.Clamp(configuration.GetValue("Research:TimeoutSeconds", 300), 1, 300);
    public void Dispose() => Executions.Dispose();
}
