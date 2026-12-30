namespace Atlas.Api.Continuity;

/// <summary>Exact, case-insensitive facts. Free-form appliesWhen remains evidence, never executable policy.</summary>
internal static class Applicability
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    private static void Identifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 100 ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw AtlasProblem.Invalid("Use 1–100 letters, digits, dots, underscores or hyphens for scope keys, decisions and outcomes.");
        LibraryText.Check(value);
    }

    private static void Value(string? value)
    {
        if (LibraryText.Required(value, 128) != value || value!.Any(char.IsControl))
            throw AtlasProblem.Invalid("Use a single scope value without leading or trailing whitespace.");
        LibraryText.CheckPortable(value);
    }

    public static void Validate(KnowledgeRecord r)
    {
        if (r.Decision != null || r.Outcome != null)
        {
            Identifier(r.Decision);
            Identifier(r.Outcome);
            if (r.Kind is "hypothesis" or "question")
                throw AtlasProblem.Invalid("Questions and hypotheses cannot assert a decision.");
        }
        if (r.Origin != null)
        {
            LibraryText.CheckPortable(r.Origin);
            if (LibraryText.Required(r.Origin, 256) != r.Origin || r.Origin.Any(char.IsControl))
                throw AtlasProblem.Invalid("Supply one portable evidence origin.");
        }
        if (r.When == null) return;
        if (r.When.Count is 0 or > 16 || r.When.Keys.Distinct(Names).Count() != r.When.Count)
            throw AtlasProblem.Invalid("Specify 1–16 distinct conditions.");
        foreach (var (key, values) in r.When)
        {
            Identifier(key);
            if (values is not { Length: > 0 and <= 32 } || values.Distinct(Names).Count() != values.Length)
                throw AtlasProblem.Invalid("Each condition requires 1–32 distinct allowed values.");
            foreach (var value in values) Value(value);
        }
    }

    public static Dictionary<string, string> Facts(Dictionary<string, string>? input)
    {
        var facts = new Dictionary<string, string>(Names);
        if (input == null) return facts;
        if (input.Count > 64) throw AtlasProblem.Invalid("Supply up to 64 facts.");
        foreach (var (name, value) in input)
        {
            Identifier(name);
            Value(value);
            if (!facts.TryAdd(name, value)) throw AtlasProblem.Invalid("Specify each fact once.");
        }
        return facts;
    }

    public static KnowledgeRecord Evaluate(KnowledgeRecord r, Dictionary<string, string> facts)
    {
        if (!r.Active) return r with { Status = "historical" };
        if (r.When == null) return r with { Status = r.Decision == null ? "unscoped" : "applicable" };
        var missing = new List<string>();
        foreach (var (key, allowed) in r.When)
        {
            if (!facts.TryGetValue(key, out var value)) missing.Add(key);
            else if (!allowed.Contains(value, Names)) return r with { Status = "excluded" };
        }
        return missing.Count == 0 ? r with { Status = "applicable" }
            : r with { Status = "needsFacts", MissingFacts = [.. missing.Order(Names)] };
    }
}
