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
try
{
    return Run(args);
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
    or ArgumentException or InvalidOperationException or JsonException or NotSupportedException)
{
    Console.Error.WriteLine(error is JsonException ? "Invalid JSON. Check the fields, casing and types." : error.Message);
    return 2;
}

int Run(string[] argv)
{
    if (argv is ["--version"])
    {
        var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        Console.WriteLine(version!.InformationalVersion.Split('+')[0]);
        return 0;
    }
    var root = Directory.GetCurrentDirectory();
    if (argv is ["--root", var path, .. var rest])
    {
        root = Path.GetFullPath(path);
        argv = rest;
    }
    var adapters = Adapters.Select(root, ref argv, Print);
    if (adapters == null) return 0;
    var changes = new Contributions(root, sources: adapters.Sources);
    var query = new Query(root, sources: adapters.Sources);
    var events = new Events(root);
    var store = new Store(root);
    T Input<T>() where T : class
    {
        var data = new char[1024 * 1024 + 1];
        var length = Console.In.ReadBlock(data, 0, data.Length);
        if (length == data.Length) throw new InvalidDataException("Input exceeds 1 Mi characters.");
        return JsonSerializer.Deserialize<T>(data.AsSpan(0, length), json)
            ?? throw new InvalidDataException("Provide a JSON object on stdin.");
    }
    void Print(object data) => Console.WriteLine(JsonSerializer.Serialize(data, json));
    void Receipt(Lesson l) => Print(new { lesson = l, version = l.Id.Contains('#') ? null : Store.Version(l) });
    if (argv is [] or ["--help"] or ["help"])
    {
        Console.WriteLine("""
            atlas [--root DIRECTORY] COMMAND          (current directory by default)
            init [--guide AGENTS.md|CLAUDE.md | --no-guide]
                Create .atlas and create or reuse local Git history. By default, add instructions
                to AGENTS.md and an existing CLAUDE.md. Select one guide or skip both.
            agent                                    one normalized host event on stdin
            context [--task TEXT] [--budget BYTES] [--specialist ID] [--fact KEY=VALUE]...
            specialist list | specialist save [VERSION]    read specialist JSON on stdin to save
            dependency list | dependency remove ALIAS [--expect DIGEST]
            dependency add ALIAS DIRECTORY REV [SPECIALIST_ID]
            dependency update ALIAS DIRECTORY REV [SPECIALIST_ID] [--expect DIGEST]
                Copy reviewed records from a local Git snapshot. Without an ID, add copies all
                specialists and update keeps the current selection.
                Review the vendored Markdown and commit it with the rest of .atlas.
            search TERM | inspect ID | history [ID]
            Add --at REV last to context, search, inspect, audit, verify or list for a committed snapshot.
            contribute [--accept]                    read a JSON proposal from stdin
            amend VERSION [--accept]                 replace by ID from stdin
            review ID STATUS VERSION                 explicitly set a new state
            verify | audit | reconcile [--apply]
            observe KIND ID | pending | checkpoint | ack ID
            Use a trusted folder. Only a new repository gets an initial metadata commit.
            Review and commit subsequent edits with Git. Changes stay local.
            """);
        Adapters.Help();
        return 0;
    }
    switch (argv)
    {
        case ["init"] or ["init", "--no-guide"] or ["init", "--guide", "AGENTS.md" or "CLAUDE.md"]:
            var guide = argv.Length == 3 ? argv[2] : null;
            string[] guides = guide != null ? [guide] : argv.Length == 1 ? Guidance.DefaultGuides(root) : [];
            var state = Guidance.Initialize(root, guides, guide == null);
            Print(new { schema = 1, state.History, state.InitialCommit, state.Warning, guide, guides });
            return 0;
        case ["specialist", "save"] or ["specialist", "save", _]:
            var specialist = Input<Specialist>();
            store.SaveSpecialist(specialist, argv.Length == 3 ? argv[2] : null);
            Print(new { specialist, version = Store.Version(specialist) });
            return 0;
        case ["dependency", "add" or "update" or "remove", var alias, .. var options]:
            string? expected = null;
            if (options is [.. var prefix, "--expect", var digest])
            {
                options = prefix;
                expected = digest;
            }
            if (argv[1] == "remove" && options.Length == 0)
                store.RemoveDependency(alias, expected);
            else if (argv[1] != "remove" && options.Length is 2 or 3)
                Print(store.AddDependency(alias, options[0], options[1],
                    options.Length == 3 ? options[2] : null, argv[1] == "update", expected));
            else return Usage();
            return 0;
        case ["agent"]:
            Print(Input<AgentEvent>().Handle(query, changes, events));
            return 0;
        case ["observe", var kind, var key]:
            Print(events.Observe(kind, key));
            return 0;
        case ["pending"]:
            Print(events.Pending());
            return 0;
        case ["checkpoint"]:
            var pending = events.Pending();
            Print(new { pending, instruction = pending.Count > 0 ? Guidance.Checkpoint : null });
            return 0;
        case ["ack", var signal]:
            events.Acknowledge(signal);
            return 0;
        case ["contribute"] or ["contribute", "--accept"] or ["amend", _] or ["amend", _, "--accept"]:
            var input = Input<Lesson>();
            Receipt(changes.Contribute(input, argv[0] == "amend" ? argv[1] : null,
                argv.Length == (argv[0] == "amend" ? 3 : 2)));
            return 0;
        case ["review", var id, var status, var version]:
            Receipt(changes.Review(id, status, version));
            return 0;
        case ["history"]:
            Console.Write(new GitHistory(root).StoreHistory());
            return 0;
        case ["history", var topic]:
            Console.Write(query.History(topic));
            return 0;
        case ["reconcile"] or ["reconcile", "--apply"]:
            var findings = changes.Reconcile(argv.Length == 2);
            Print(findings);
            return 0;
    }

    string? at = null;
    if (argv is [.. var command, "--at", var rev])
    {
        at = rev;
        argv = command;
    }
    switch (argv)
    {
        case ["specialist", "list"]:
            Print(query.Specialists(at).Select(s => new
            {
                specialist = s, version = s.Id.Contains('#') ? null : Store.Version(s)
            }));
            return 0;
        case ["dependency", "list"]:
            Print(query.Dependencies(at));
            return 0;
        case ["context", .. var flags]:
            var facts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string? selected = null;
            string? task = null;
            int? budget = null;
            while (flags is [var flag, var value, .. var tail])
            {
                if (flag == "--task" && task == null) task = value;
                else if (flag == "--specialist" && selected == null) selected = value;
                else if (flag == "--fact" && value.Split('=', 2) is [var fact, var answer])
                {
                    if (!facts.TryAdd(fact, answer)) throw new InvalidDataException("Specify each fact once.");
                }
                else if (flag == "--budget" && budget == null && int.TryParse(value, out var size) && size >= 0) budget = size;
                else return Usage();
                flags = tail;
            }
            if (flags.Length != 0) return Usage();
            Console.Write(query.Context(task ?? "", budget ?? 4096, at, facts, selected));
            return 0;
        case ["inspect", var name]:
            Receipt(query.All(at).SingleOrDefault(l => l.Id == name) ?? throw new InvalidDataException("Unknown record."));
            return 0;
        case ["search", var term]:
            Print(query.Search(term, at));
            return 0;
        case ["verify"] or ["audit"]:
            var issues = argv[0] == "verify" ? query.Verify(at) : query.Audit(at);
            Print(issues);
            return argv[0] == "verify" && issues.Count > 0 ? 1 : 0;
        default: return Usage();
    }
}

static int Usage()
{
    Console.Error.WriteLine("Unknown command or options. Run atlas --help.");
    return 2;
}
