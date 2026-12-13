using System.Text;
using System.Text.Json;
using Atlas.Api.Research;

namespace Atlas.Api.Context;

public sealed class ContextPolicy(IConfiguration configuration, IResearchEngine engine)
{
    // Used only for JSON model input, never embedded into an HTML document. Avoid turning
    // Unicode and code punctuation into repeated escape sequences before the model sees it.
    internal static readonly JsonSerializerOptions PromptJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public int OutputReserveTokens => Math.Clamp(configuration.GetValue("Context:OutputReserveTokens", 8192), 1024, 32768);
    public int? ModelContextTokens
    {
        get
        {
            var model = engine.Info.Model;
            var entry = configuration.GetSection("Context:ModelContextTokens").GetChildren()
                .FirstOrDefault(x => string.Equals(x.Key, model, StringComparison.Ordinal));
            var configured = entry?.Get<int?>() ?? configuration.GetValue<int?>("Context:DefaultModelContextTokens");
            return configured is >= 16_384 and <= 2_000_000 ? configured : null;
        }
    }

    public int InputTokenBudget => Math.Clamp(configuration.GetValue("Context:InputTokenLimit", 32768), 4096, 65536);
    public static int EstimateTokens(string? text) => string.IsNullOrEmpty(text) ? 0 : checked((Encoding.UTF8.GetByteCount(text) + 2) / 3);
}
