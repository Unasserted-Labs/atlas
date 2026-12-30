using Atlas.Api.Continuity;
using Atlas.Api.Hosting;

if (args is ["migrate", ..]) { Environment.ExitCode = MigrationCommand.Run(args); return; }
if (args is ["export-checkpoints", ..]) { Environment.ExitCode = CheckpointExport.Run(args); return; }
if (args is ["attach" or "attachments" or "detach", ..])
{
    Console.Error.WriteLine("Private attachments were removed. Use reviewed .atlas/dependencies files.");
    Environment.ExitCode = 1;
    return;
}
if (args is ["init" or "rotate" or "store" or "--local-mcp", ..])
{
    Environment.ExitCode = await Headless.RunAsync(args);
    return;
}
if (args is ["--codex-hook"] or ["--codex-hook", "--session", _])
{
    Environment.ExitCode = await CodexAdapter.RunAsync(args.Length == 3 ? args[2] : null);
    return;
}
if (args is ["--project-mcp"] or ["--project-mcp", "--session", _])
{
    Environment.ExitCode = await ProjectMcpHost.RunAsync(args.Length == 3 ? new ProjectTransport(args[2]) : null);
    return;
}
var launch = LocalLaunchOptions.Parse(args);
if (launch.ShowHelp)
{
    Console.WriteLine(LocalAppHost.Help);
    Console.WriteLine(Headless.Help);
    Console.WriteLine(MigrationCommand.Help);
    Console.WriteLine(CheckpointExport.Help);
    return;
}
await AtlasHost.Build(launch).RunAsync();

public partial class Program { }
