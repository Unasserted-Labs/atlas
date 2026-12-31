namespace Atlas.Portable;

/// <summary>Draft edits and review decisions are separate, version-checked operations.</summary>
public sealed class Contributions(string root)
{
    private readonly Store store = new(root);

    public Lesson Contribute(Lesson input, string? expected = null)
    {
        Store.Validate(input);
        if (input.Status != "proposed")
            throw new InvalidDataException("Submit a proposal. Use an explicit review to set status.");
        var rows = store.ReadAll();
        var old = rows.SingleOrDefault(r => r.Id == input.Id);
        if (old != null && old.Status != "proposed")
            throw new InvalidDataException("Only proposals can be edited. Create a separate proposal.");
        if (old != null && expected == null)
            throw new InvalidDataException("Existing record. Amend with its current version.");
        if (old == null && expected != null)
            throw new InvalidDataException("Unknown proposal. Reload before editing.");
        if (rows.Any(r => r.Id != input.Id && r.Scope == input.Scope && r.Body.Trim() == input.Body.Trim()
            && r.Status is "accepted" or "proposed"))
            throw new InvalidDataException("That guidance already exists in this scope.");
        store.Save(input, expected);
        return input;
    }

    public Lesson Review(string id, string status, string version)
    {
        var current = store.ReadAll().SingleOrDefault(x => x.Id == id)
            ?? throw new InvalidDataException("Unknown record.");
        var allowed = (current.Status, status) switch
        {
            ("proposed", "accepted" or "rejected") => true,
            ("accepted", "challenged" or "superseded") => true,
            ("challenged", "accepted" or "superseded" or "rejected") => true,
            ("superseded" or "rejected", "archived") => true,
            _ => false
        };
        if (!allowed) throw new InvalidDataException("Invalid review transition.");
        var next = current with { Status = status };
        store.Save(next, version);
        return next;
    }
}
