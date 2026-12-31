using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Atlas.Portable;

public sealed partial class Store
{
    private const int Schema = 1;
    private const int RecordLimit = 1024 * 1024;
    private const int FileLimit = 64 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        NewLine = "\n"
    };

    private sealed record Header(int Schema, string Id, string Kind, string Scope, string Title,
        string Evidence, string Origin, string? Key = null,
        string? Choice = null, string? Path = null, string? Revision = null, string? EventId = null,
        string[]? Specialists = null, string? Supersedes = null, Dictionary<string, string[]>? When = null,
        string[]? Sources = null, string? Limitations = null, string? AppliesWhen = null, string? Check = null,
        string? Author = null, DateTime? Created = null, bool? Dirty = null, string? SourceOrigin = null);

    public static Lesson Parse(string text, string id)
    {
        ValidateId(id);
        if (Utf8.GetByteCount(text) > RecordLimit) throw new InvalidDataException("Record exceeds 1 MiB.");
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        var end = text.IndexOf("\n---\n", StringComparison.Ordinal);
        if (!text.StartsWith("---\n", StringComparison.Ordinal) || end < 5)
            throw new InvalidDataException("Enclose the JSON header between two --- lines before the Markdown.");
        Header? h;
        try { h = JsonSerializer.Deserialize<Header>(text[4..end], Json); }
        catch (JsonException) { throw new InvalidDataException("Invalid record header. Check required and duplicate fields."); }
        if (h?.Schema != Schema) throw new InvalidDataException("Unsupported record schema.");
        if (h.Id != id) throw new InvalidDataException("Record ID must match its filename.");
        var lesson = new Lesson(id, h.Kind, h.Scope, h.Title, text[(end + 5)..].Trim('\n'), h.Evidence,
            h.Origin, h.Key, h.Choice, h.Path, h.Revision, h.EventId,
            h.Specialists, h.Supersedes, h.When, h.Sources, h.Limitations, h.AppliesWhen, h.Check,
            h.Author, h.Created, h.Dirty, h.SourceOrigin);
        Validate(lesson);
        return lesson;
    }

    public static string Render(Lesson lesson)
    {
        Validate(lesson);
        var header = new Header(Schema, lesson.Id, lesson.Kind, lesson.Scope, lesson.Title,
            lesson.Evidence, lesson.Origin, lesson.Key, lesson.Choice, lesson.Path,
            lesson.Revision, lesson.EventId, lesson.Specialists, lesson.Supersedes, lesson.When,
            lesson.Sources, lesson.Limitations, lesson.AppliesWhen, lesson.Check, lesson.Author,
            lesson.Created, lesson.Dirty, lesson.SourceOrigin);
        return "---\n" + JsonSerializer.Serialize(header, Json) + "\n---\n\n" +
            lesson.Body.Replace("\r\n", "\n").Trim('\n') + "\n";
    }

    public static string Version(Lesson lesson) =>
        Convert.ToHexStringLower(SHA256.HashData(Utf8.GetBytes(Render(lesson))));

    private const RegexOptions Safe = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    // Keep the same credential and local-path safeguards as Atlas.Api.LibraryText, without a server dependency.
    private static readonly Regex Secrets = new(
        @"atlas_(?:agent|project)_|xox[baprs]-|AKIA[A-Z0-9]{16}|sk-[\w-]{12,}|gh[pousr]_\w{12,}|github_pat_|eyJ[\w-]+\.[\w-]+\.[\w-]+|bearer\s+[\w.+/-]{6,}|-----BEGIN [\w ]*PRIVATE KEY|https?://[^\s/]+@|(?:api[-_ ]?key|password|passwd|client[-_]?secret|authorization|access[-_]?token|refresh[-_]?token|token|secret|signature|sig)[\s""']*[:=]\s*[^,\s}]+",
        Safe | RegexOptions.IgnoreCase);
    private static readonly Regex LocalPath = new(
        @"file:[/\\]|(?:^|[\s""'(`=<>\[{:])(?:[a-z]:[/\\]|\\\\|~[/\\]|/[^\s/])",
        Safe | RegexOptions.IgnoreCase);
    private static readonly Regex Device = new(@"\A(?:aux|con|nul|prn|com[1-9]|lpt[1-9])(?:\.|\z)",
        Safe | RegexOptions.IgnoreCase);

    public static bool IsDeviceName(string name) => Device.IsMatch(name);

    public static void ValidateId(string id) => ValidateSlug(id, "ID");

    internal static void ValidateSlug(string value, string name)
    {
        if (string.IsNullOrEmpty(value) || !Regex.IsMatch(value, @"\A[a-z0-9][a-z0-9._-]{0,79}\z", Safe)
            || IsDeviceName(value) || Secrets.IsMatch(value))
            throw new InvalidDataException($"Invalid {name}. Use 1–80 lowercase letters, digits, dots, underscores or hyphens, starting with a letter or digit.");
    }

    private static void CheckText(string value, string name, int limit, bool multiline = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit ||
            value.Any(c => char.IsControl(c) && !(multiline && c is '\t' or '\n')))
            throw new InvalidDataException($"Provide {name} with 1–{limit} characters" +
                (multiline ? "." : " on a single line."));
        Utf8.GetByteCount(value);
        if (Secrets.IsMatch(value)) throw new InvalidDataException($"Remove possible credentials from {name}.");
        if (LocalPath.IsMatch(value)) throw new InvalidDataException($"Remove machine-specific paths from {name}.");
    }

    internal static bool IsKind(string kind) => kind is "principle" or "decision" or "experience" or "procedure" or "fact" or "preference" or "hypothesis"
            or "requirement" or "failure" or "measurement" or "question" or "discovery" or "correction";

    internal static bool IsGuidance(Lesson lesson) => lesson.Kind is not ("question" or "hypothesis");

    public static void Validate(Lesson lesson)
    {
        ValidateId(lesson.Id);
        if (!IsKind(lesson.Kind))
            throw new InvalidDataException("Unknown lesson kind.");
        ValidateSlug(lesson.Origin, "origin");
        CheckText(lesson.Scope, "scope", 256);
        CheckText(lesson.Title, "title", 256);
        CheckText(lesson.Body?.Replace("\r\n", "\n") ?? "", "body", 32000, multiline: true);
        CheckText(lesson.Evidence, "evidence", 1024, multiline: true);
        if ((lesson.Key == null) != (lesson.Choice == null)) throw new InvalidDataException("Supply key and choice together.");
        if (lesson.Key != null) CheckText(lesson.Key, "key", 256);
        if (lesson.Choice != null) CheckText(lesson.Choice, "choice", 256);
        if (lesson.EventId != null) ValidateId(lesson.EventId);
        if (!IsGuidance(lesson) && (lesson.Key != null || lesson.Supersedes != null))
            throw new InvalidDataException("A question or hypothesis cannot decide or replace a rule.");
        if (lesson.Kind == "correction" && lesson.Supersedes == null)
            throw new InvalidDataException("A correction must identify the lesson it supersedes.");
        if (lesson.Supersedes != null) ValidateId(lesson.Supersedes);
        if (lesson.Specialists != null)
        {
            foreach (var id in lesson.Specialists) ValidateId(id);
            if (lesson.Specialists.Distinct().Count() != lesson.Specialists.Length)
                throw new InvalidDataException("Use each specialist only once per lesson.");
        }
        if (lesson.Sources != null) References(lesson.Sources, 128, 512);
        if (lesson.Limitations != null) CheckText(lesson.Limitations, "limitations", 1000, multiline: true);
        if (lesson.AppliesWhen != null) CheckText(lesson.AppliesWhen, "appliesWhen", 1000, multiline: true);
        if (lesson.Check != null) CheckText(lesson.Check, "check", 1000, multiline: true);
        if (lesson.Author != null) CheckText(lesson.Author, "author", 256);
        if (lesson.SourceOrigin != null) CheckText(lesson.SourceOrigin, "sourceOrigin", 256);
        if (lesson.When != null)
        {
            if (lesson.When.Count is 0 or > 16 || lesson.When.Keys.Distinct(Names).Count() != lesson.When.Count)
                throw new InvalidDataException("Specify 1–16 distinct conditions.");
            foreach (var (key, values) in lesson.When)
            {
                if (values is not { Length: > 0 and <= 32 } || values.Distinct(FactValues(key)).Count() != values.Length)
                    throw new InvalidDataException("Specify 1–32 distinct values per condition.");
                foreach (var value in values) ValidateFact(key, value);
            }
        }
        // Source references are labels. Never open a path from a lesson.
        if (lesson.Path != null) CheckText(lesson.Path, "path", 512);
        if (lesson.Revision != null) CheckText(lesson.Revision, "revision", 256);
    }

    internal static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal static StringComparer FactValues(string key) =>
        key.EndsWith(".version", StringComparison.OrdinalIgnoreCase) ? StringComparer.Ordinal : Names;

    internal static void ValidateFact(string key, string value)
    {
        CheckText(key, "fact name", 100);
        if (!Regex.IsMatch(key, @"\A[a-zA-Z0-9._-]+\z", Safe))
            throw new InvalidDataException("Use ASCII letters, numbers, dots, underscores and hyphens for fact names.");
        CheckText(value, "fact value", 128);
        if (value.Trim() != value) throw new InvalidDataException("Trim leading and trailing whitespace from fact values.");
    }

    private static void References(string[] values, int count, int length)
    {
        if (values.Length > count) throw new InvalidDataException($"Specify up to {count} references.");
        foreach (var value in values)
        {
            CheckText(value, "reference", length);
            if (value.StartsWith('/') || value.StartsWith('\\') || (value.Length > 1 && value[1] == ':')
                || value.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || value.Replace('\\', '/').Split('/').Contains(".."))
                throw new InvalidDataException("Use relative paths or public URLs for references.");
        }
    }
}
