namespace Atlas.Api.Research;

public record EvidenceSource(string Title, string Url, string Excerpt);
public record EvidenceFinding(string Text, int[] SourceIndexes, string Confidence)
{
    public string? Topic { get; init; }
    public string? Kind { get; init; }
    public string Action { get; init; } = "add";
    public string? ArtifactId { get; init; }
}
public record ResearchInput(string Title, string Question, string Instructions, string Context)
{
    public bool ExplicitResearch { get; init; }
    public EngineInfo? ExpectedProvider { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Func<ChatProgress, CancellationToken, Task>? Progress { get; init; }
    public int InputTokenBudget { get; init; } = 65_536;
    public int? ModelContextTokens { get; init; }
    public int OutputReserveTokens { get; init; } = 8192;
}
public record ResearchUsage(long? InputTokens = null, long? OutputTokens = null, int? SearchCalls = null);
/// <summary>Observed provider activity, a provisional readable answer snapshot, or invocation accounting.
/// Content is not validated evidence until ChatAsync completes. Never contains raw reasoning or tool arguments.</summary>
public record ChatProgress(string Kind, int Ordinal, string? Text = null, string? ResponseId = null,
    ResearchUsage? Usage = null, string? Outcome = null);
public record ResearchOutput(string Summary, IReadOnlyList<EvidenceSource> Sources, IReadOnlyList<EvidenceFinding> Findings, ResearchUsage? Usage = null)
{
    public string? Subject { get; init; }
    public string? ReuseSnapshot { get; init; }
    public string? RelatedSnapshot { get; init; }
    public string? InheritSnapshot { get; init; }
}
public record ChatInput(string Question, string Instructions, string Context, IReadOnlyList<ChatTurn> History)
{
    public int InputTokenBudget { get; init; } = 32768;
    public int? ModelContextTokens { get; init; }
    public int OutputReserveTokens { get; init; } = 8192;
    public EngineInfo? ExpectedProvider { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Func<ChatProgress, CancellationToken, Task>? Progress { get; init; }
}
public record ChatTurn(string Role, string Content);
public record ChatOutput(string Content, ResearchUsage? Usage = null, bool OfferResearch = false);
public record ResearchInvocationObservation(int Ordinal, string Outcome, ResearchUsage? Usage = null, string? ResponseId = null);
public record EngineInfo(string Mode, string Label, bool Configured, string Detail, string Model);
public interface IResearchEngine
{
    EngineInfo Info { get; }
    Task<ResearchOutput> ResearchAsync(ResearchInput input, CancellationToken ct);
    Task<ChatOutput> ChatAsync(ChatInput input, CancellationToken ct);
}
