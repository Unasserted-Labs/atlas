using Atlas.Api.Research;

namespace Atlas.Api.Providers;

public sealed class ProviderControl(ProviderSettings settings, IResearchEngine engine, ChatGptAuthService auth,
    WorkRuntime runtime)
{
    public object Status() => new { Provider = engine.Info, Connection = auth.Status };
    public async Task<object> ModelsAsync(CancellationToken ct) => new { Models = await auth.ListModelsAsync(ct) };
    public async Task<object> DisconnectAsync(CancellationToken ct) => new { Connected = false, Detail = await auth.SignOutAsync(ct) };

    public async Task<EngineInfo> ConfigureAsync(ProviderConfigurationRequest request, CancellationToken ct)
    {
        var mode = request.Mode?.Trim().ToLowerInvariant() ?? "";
        if (mode == "chatgpt" && auth.Status.PlanEnabled)
        {
            var model = string.IsNullOrWhiteSpace(request.Model) ? settings.Current.Model : request.Model.Trim();
            var available = await auth.ListModelsAsync(ct);
            if (!available.Any(x => x.Id == model))
                throw new ProviderException("Choose a model from the connected ChatGPT account's current model list.", 400);
        }
        if (!runtime.Executions.Wait(0)) throw new ProviderException("Finish active sessions before changing provider.", 409);
        var slots = 1;
        try
        {
            for (; slots < runtime.Concurrency; slots++)
                if (!runtime.Executions.Wait(0)) throw new ProviderException("Finish active sessions before changing provider.", 409);
            settings.Update(mode, request.Model);
            return engine.Info;
        }
        finally { runtime.Executions.Release(slots); }
    }
}
