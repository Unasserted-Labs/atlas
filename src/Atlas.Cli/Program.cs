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
    var root = Directory.GetCurrentDirectory();
    if (argv is ["--root", var path, .. var rest])
    {
        root = Path.GetFullPath(path);
        argv = rest;
    }
    var changes = new Contributions(root);
    var store = new Store(root);
    var query = new Query(root);
    var events = new Events(root);
    T Input<T>() where T : class
    {
        var data = new char[65537];
        var length = Console.In.ReadBlock(data, 0, data.Length);
        if (length == data.Length) throw new InvalidDataException("Input exceeds 64 Ki characters.");
        return JsonSerializer.Deserialize<T>(data.AsSpan(0, length), json)
            ?? throw new InvalidDataException("Provide a JSON object on stdin.");
    }
    void Print(object data) => Console.WriteLine(JsonSerializer.Serialize(data, json));
    void Receipt(Lesson l) => Print(new { lesson = l, version = Store.Version(l) });
    if (argv is [] or ["--help"] or ["help"])
    {
        Console.WriteLine("""
            atlas-repo [--root PROJECT] COMMAND      (current directory by default)
            init [--guide AGENTS.md|CLAUDE.md]       initialize tracked Markdown
            agent                                    one normalized host event on stdin
            install-hook                             add a local Git post-commit reminder
            context [--task TEXT] [--budget BYTES] [--at REV]
            search TERM [--at REV] | inspect ID [--at REV] | history ID
            contribute [--accept]                    read a JSON proposal from stdin
            amend VERSION [--accept]                 replace by ID from stdin
            review ID STATUS VERSION                 explicitly set a new state
            verify [--at REV] | audit [--at REV] | reconcile [--apply]
            observe KIND ID | observe commit | observe test ID --trx FILE
            pending | checkpoint | ack ID           local work reminders
            Inputs require trusted projects. Writes never stage, commit or transmit data.
            """);
        return 0;
    }
    switch (argv)
    {
        case ["init"]:
            store.Init();
            Print(new { schema = 1 });
            return 0;
        case ["init", "--guide", var guide]:
            if (guide is not ("AGENTS.md" or "CLAUDE.md")) return Usage();
            store.Init();
            Guidance.Install(root, guide);
            Print(new { schema = 1, guide });
            return 0;
        case ["agent"]:
            Print(Input<AgentEvent>().Handle(root));
            return 0;
        case ["install-hook"]:
            CommitHook.Install(root);
            Print(new { hook = ".git/hooks/post-commit", requires = "Default Git hook directory and atlas-repo on PATH" });
            return 0;
        case ["observe", "commit"]:
            Print(events.Commit());
            return 0;
        case ["observe", "test", var run, "--trx", var trx]:
            Print(events.Tests(run, trx));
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
        case ["context", .. var flags]:
            string? task = null;
            int? budget = null;
            while (flags is [var flag, var value, .. var tail])
            {
                if (flag == "--task" && task == null) task = value;
                else if (flag == "--budget" && budget == null && int.TryParse(value, out var size) && size >= 0) budget = size;
                else return Usage();
                flags = tail;
            }
            if (flags.Length != 0) return Usage();
            Console.Write(query.Context(task ?? "", budget ?? 4096, at));
            return 0;
        case ["inspect", var name]:
            Receipt(query.All(at).SingleOrDefault(l => l.Id == name) ?? throw new InvalidDataException("Unknown record."));
            return 0;
        case ["search", var term]:
            Print(query.Search(term, at));
            return 0;
        case ["verify"] or ["audit"]:
            var issues = query.Audit(at);
            Print(issues);
            return argv[0] == "verify" && issues.Count > 0 ? 1 : 0;
        default: return Usage();
    }
}

static int Usage()
{
    Console.Error.WriteLine("Unknown command or options. Run atlas-repo --help.");
    return 2;
}
