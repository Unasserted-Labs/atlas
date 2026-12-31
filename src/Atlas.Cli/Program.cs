using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Atlas.Portable;

Console.OutputEncoding = new UTF8Encoding(false);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Strict)
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
};
void Print(object data) => Console.WriteLine(JsonSerializer.Serialize(data, json));

try
{
    if (args is ["--version"])
    {
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        Console.WriteLine(version!.InformationalVersion.Split('+')[0]);
        return 0;
    }
    var root = Directory.GetCurrentDirectory();
    if (args is ["--root", var path, .. var rest])
    {
        root = Path.GetFullPath(path);
        args = rest;
    }
    var store = new Store(root);
    switch (args)
    {
        case [] or ["--help"] or ["help"]:
            Console.WriteLine("""
                atlas [--root DIRECTORY] COMMAND          (current directory by default)
                init [--no-guide]
                    Create .atlas and add discovery instructions to AGENTS.md unless skipped.
                    Reuse a containing checkout or start Git history with a metadata-only commit.
                verify [--at REV]
                    Validate the store and report findings as JSON. Check evidence by hand.
                dependency list [--at REV]
                dependency add ALIAS DIRECTORY REV [SPECIALIST_ID] [--target LABEL]
                dependency update ALIAS DIRECTORY REV [SPECIALIST_ID] [--target LABEL] [--expect DIGEST]
                dependency remove ALIAS [--expect DIGEST]
                    Copy lessons from a local Git revision. For a published specialist,
                    supply its ID and the exact target release. Updates keep both by default.
                    Omit the ID to copy an entire unversioned folder.
                    Review the Markdown and commit changes with Git.
                """);
            return 0;
        case ["init"] or ["init", "--no-guide"]:
            var includeGuide = args.Length == 1;
            var state = Guidance.Initialize(root, includeGuide);
            string[] guides = includeGuide ? ["AGENTS.md"] : [];
            Print(new { schema = 1, state.History, state.InitialCommit, state.Warning, guides });
            return 0;
        case ["verify"] or ["verify", "--at", _]:
            var issues = new Query(root).Verify(args.Length == 3 ? args[2] : null);
            Print(issues);
            return issues.Count == 0 ? 0 : 1;
        case ["dependency", "list"] or ["dependency", "list", "--at", _]:
            Print(new Query(root).Dependencies(args.Length == 4 ? args[3] : null));
            return 0;
        case ["dependency", "add" or "update" or "remove", var alias, .. var options]:
            string? expected = null, target = null;
            while (options is [.. var prefix, var flag, var value] && flag.StartsWith("--", StringComparison.Ordinal))
            {
                if (flag == "--expect" && args[1] != "add" && expected == null && value.Length > 0)
                    expected = value;
                else if (flag == "--target" && args[1] != "remove" && target == null && value.Length > 0)
                    target = value;
                else throw new ArgumentException("Invalid or repeated dependency option. Run atlas --help.");
                options = prefix;
            }
            if (args[1] == "remove" && options.Length == 0)
                store.RemoveDependency(alias, expected);
            else if (args[1] != "remove" && options.Length is 2 or 3)
                Print(store.AddDependency(alias, options[0], options[1],
                    options.Length == 3 ? options[2] : null, args[1] == "update", expected, target));
            else break;
            return 0;
    }
    Console.Error.WriteLine("Unknown command or options. Run atlas --help.");
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
    or ArgumentException or InvalidOperationException or JsonException or NotSupportedException)
{
    Console.Error.WriteLine(error is JsonException ? "Invalid JSON. Check the fields, casing and types." : error.Message);
    return 2;
}
