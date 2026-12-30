namespace Atlas.Portable;

/// <summary>An active assistant proposes changes. Admitting a claim is a distinct, explicit decision.</summary>
public sealed class Contributions(string root, IHistoryAdapter? history = null, ISourceAdapter? sources = null)
{
    private readonly Store store = new(root);

    public Lesson Contribute(Lesson input, string? expected = null, bool accept = false, bool draftOnly = false)
    {
        Store.Validate(input);
        sources?.ValidateSource(input);
        if (input.Status != "proposed")
            throw new InvalidDataException("Submit a proposal. Use an explicit review to set status.");
        var next = accept ? input with { Status = "accepted" } : input;
        var rows = store.ReadAll();
        var old = rows.SingleOrDefault(r => r.Id == next.Id);
        if (draftOnly && (accept || old != null && old.Status != "proposed"))
            throw new InvalidDataException("Host events may only change proposals.");
        if (next.EventId != null)
        {
            var replay = rows.FirstOrDefault(r => r.EventId == next.EventId && r.Id == next.Id);
            if (replay != null && Store.Version(replay) == Store.Version(next)) return replay;
            if (replay != null) throw new InvalidDataException("Use a new event ID for a different update.");
        }
        if (old != null && expected == null)
            throw new InvalidDataException("Existing record. Amend with its current version.");
        if (old == null && expected != null)
            throw new InvalidDataException("Unknown record. Contribute first.");
        if (old != null && old.Status is not ("proposed" or "challenged" or "accepted"))
            throw new InvalidDataException("Retired records cannot be edited. Create a new record.");
        if (old?.Status == "accepted" && !accept)
            throw new InvalidDataException("Review before replacing accepted guidance, or contribute a separate proposal.");
        if (rows.Any(r => r.Id != next.Id && r.Scope == next.Scope && r.Body.Trim() == next.Body.Trim()
            && r.Status is "accepted" or "proposed"))
            throw new InvalidDataException("That guidance already exists in this scope.");
        store.Save(next, expected);
        return next;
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
        if (status == "accepted") sources?.ValidateSource(current);
        var next = current with { Status = status };
        store.Save(next, version);
        return next;
    }

    public IReadOnlyList<Finding> Reconcile(bool apply)
    {
        var snapshot = store.ReadAll().ToDictionary(x => x.Id, Store.Version);
        var issues = new Query(root, history, sources).Audit();
        // Never auto-resolve either side of a conflict. A partial write or a
        // concurrent edit could otherwise make the other side look authoritative.
        var disputed = issues.Where(x => x.Code == "conflict").Select(x => x.Id).ToHashSet();
        if (apply)
            foreach (var id in issues.Where(x => x.Code is not ("duplicate" or "unverified-source" or "pending-change") && !disputed.Contains(x.Id))
                         .Select(x => x.Id).Distinct())
            {
                if (!snapshot.TryGetValue(id, out var version))
                    throw new InvalidDataException("Knowledge changed during reconciliation. Rerun audit.");
                Review(id, "challenged", version);
            }
        return issues;
    }
}
