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
        string Evidence, string Origin, string Status = "proposed", string? Key = null,
        string? Choice = null, string? Path = null, string? Revision = null, string? EventId = null);

    public static Lesson Parse(string text, string id)
    {
        ValidateId(id);
        if (Utf8.GetByteCount(text) > FileLimit) throw new InvalidDataException("Record exceeds 64 KiB.");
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
            h.Origin, h.Status, h.Key, h.Choice, h.Path, h.Revision, h.EventId);
        Validate(lesson);
        return lesson;
    }

    public static string Render(Lesson lesson)
    {
        Validate(lesson);
        var header = new Header(Schema, lesson.Id, lesson.Kind, lesson.Scope, lesson.Title,
            lesson.Evidence, lesson.Origin, lesson.Status, lesson.Key, lesson.Choice, lesson.Path,
            lesson.Revision, lesson.EventId);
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

    public static void ValidateId(string id)
    {
        if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9._-]{0,79}\z", Safe)
            || Device.IsMatch(id) || Secrets.IsMatch(id))
            throw new InvalidDataException("Use a portable ID of 1–80 lowercase letters, digits, dots, underscores or hyphens, starting with a letter or digit.");
    }

    private static void CheckText(string value, string name, int limit, bool multiline = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit ||
            value.Any(c => char.IsControl(c) && !(multiline && c is '\t' or '\n')))
            throw new InvalidDataException($"Provide {name} with 1–{limit} characters" +
                (multiline ? "." : " on a single line."));
        Utf8.GetByteCount(value);
        if (Secrets.IsMatch(value)) throw new InvalidDataException($"Remove possible credentials from {name}.");
        if (LocalPath.IsMatch(value)) throw new InvalidDataException($"Use repository-relative locations in {name}.");
    }

    public static void Validate(Lesson lesson)
    {
        ValidateId(lesson.Id);
        if (lesson.Kind is not ("principle" or "decision" or "experience" or "procedure" or "fact" or "preference" or "hypothesis"))
            throw new InvalidDataException("Unknown lesson kind.");
        if (lesson.Origin is not ("maintainer" or "agent" or "git" or "review" or "test"))
            throw new InvalidDataException("Unknown lesson origin.");
        if (lesson.Status is not ("proposed" or "accepted" or "challenged" or "superseded" or "rejected" or "archived"))
            throw new InvalidDataException("Unknown lesson status.");
        CheckText(lesson.Scope, "scope", 256);
        CheckText(lesson.Title, "title", 256);
        CheckText(lesson.Body?.Replace("\r\n", "\n") ?? "", "body", 4096, multiline: true);
        CheckText(lesson.Evidence, "evidence", 1024);
        if ((lesson.Key == null) != (lesson.Choice == null)) throw new InvalidDataException("Supply key and choice together.");
        if (lesson.Key != null) CheckText(lesson.Key, "key", 256);
        if (lesson.Choice != null) CheckText(lesson.Choice, "choice", 256);
        if (lesson.EventId != null) ValidateId(lesson.EventId);
        if (lesson.Revision != null && (lesson.Revision.Length is not (40 or 64) || !lesson.Revision.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException("Provide a full Git commit ID for revision.");
        if (lesson.Path != null)
        {
            CheckText(lesson.Path, "path", 512);
            if (lesson.Path.IndexOfAny(['\\', ':', '<', '>', '"', '|', '?', '*']) >= 0 ||
                lesson.Path.Split('/').Any(part => part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
                    part.Equals(".git", StringComparison.OrdinalIgnoreCase) || Device.IsMatch(part)))
                throw new InvalidDataException("Specify a portable repository-relative file path using forward slashes.");
        }
    }
}
