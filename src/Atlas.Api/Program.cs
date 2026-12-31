using Atlas.Api.Continuity;
using Atlas.Api.Hosting;

if (args is ["migrate", ..]) { Environment.ExitCode = MigrationCommand.Run(args); return; }
if (args is ["export-checkpoints", ..]) { Environment.ExitCode = CheckpointExport.Run(args); return; }
LocalLaunchOptions launch;
try { launch = LocalLaunchOptions.Parse(args); }
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    Environment.ExitCode = 2;
    return;
}
if (launch.ShowHelp)
{
    Console.WriteLine(LocalAppHost.Help);
    Console.WriteLine(MigrationCommand.Help);
    Console.WriteLine(CheckpointExport.Help);
    return;
}
await AtlasHost.Build(launch).RunAsync();

public partial class Program { }
