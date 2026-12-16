using System.Text;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

public sealed record KnowledgeQuery(string? Handle = null, string? Pin = null, int Offset = 0, int Limit = 12,
    string? Id = null, string? Query = null, string? Specialist = null, string? Kind = null,
    string? Source = null, bool IncludeHistory = false, string? From = null, string? To = null, int ParentDepth = 0);

internal sealed partial class KnowledgeRepository
{
    // One disposable projection per repository. A pin change rebuilds from that exact manifest.
    private sealed record View(string Head, KnowledgeTopic[] Directory, KnowledgeRecord[] Records,
        Dictionary<string,string> Search, Dictionary<string,string> Topics);
    private View? cached;
    private View Index(string head)
    {
        if (cached?.Head == head) return cached;
        var snapshot = At(head);
        var topics = Topics(snapshot);
        var records = new List<KnowledgeRecord>();
        var directory = new List<KnowledgeTopic>();
        var search = new Dictionary<string,string>();
        var metadata = new Dictionary<string,string>(Names);
        foreach (var t in topics.Values.OrderBy(t => t.Name, Names))
        {
            var items = t.Records.Select(id => Get<KnowledgeRecord>(id) with { Id = id, Specialist = t.Name }).ToArray();
            var replaced = items.Select(x => x.Supersedes).OfType<string>().ToHashSet();
            directory.Add(new(t.Name, t.Description, t.Aliases, t.Paths, t.ParentId == null ? null : topics[t.ParentId].Name,
                snapshot.Topics[t.Id], items.Length - replaced.Count, t.Id, t.ParentRevision));
            metadata[t.Name] = string.Join(' ', [t.Name, t.Description, ..t.Aliases, ..t.Paths]);
            foreach (var item in items)
            {
                search[item.Id] = string.Join(' ', [item.Text, item.Basis, item.Limitations, ..item.Sources]);
                records.Add(item with { Active = !replaced.Contains(item.Id) });
            }
        }
        return cached = new(head, [..directory], records.AsEnumerable().Reverse().OrderByDescending(r => r.Created).ToArray(), search, metadata);
    }
    public KnowledgeRecord[] Records(string head) => Index(head).Records;
    public KnowledgeTopic[] DirectoryAt(string head) => Index(head).Directory;
    public string? Revision(string head) => At(head).Git.Revision;

    public object Open(string head, Project p, GitState git, KnowledgeQuery q, object? health, bool owner)
    {
        var index = Index(head);
        var page = index.Directory.Skip(q.Offset).Take(q.Limit).ToArray();
        var writable = p.Writable && p.Pin == null && head == Head(p.Branch);
        var checkpoint = At(head);
        if (!owner)
        {
            // A small directory and handoff, independent of prompt matching. Keep large arrays and
            // revision metadata behind explicit reads. Always include at least one topic per page.
            var topics = new List<object>();
            var bytes = 0;
            foreach (var topic in page)
            {
                var entry = new { topic.Name, topic.Parent, topic.Count, Description = LibraryText.Clip(topic.Description, 80) };
                bytes += Encoding.UTF8.GetByteCount(LibraryText.Encode(entry));
                if (bytes > 700 && topics.Count > 0) break;
                topics.Add(entry);
            }
            return new { Head = head, p.Branch, Writable = writable, Git = git, CheckpointRevision = checkpoint.Git.Revision,
                Summary = LibraryText.Clip(checkpoint.Summary, 140), Specialists = topics,
                Recent = index.Records.Where(r => r.Active).Take(q.Offset == 0 ? 3 : 0)
                    .Select(r => new { r.Id, r.Specialist, r.Kind, Text = LibraryText.Clip(r.Text, 160) }),
                NextOffset = Next(q.Offset, topics.Count, index.Directory.Length) };
        }
        var recent = index.Records.Where(x => x.Active).Take(3).Select(r => new {
            r.Id, r.Specialist, r.Kind, Text = LibraryText.Clip(r.Text, 200), r.Revision, r.Created, r.Active, r.Supersedes
        });
        return new { Head = head, p.Branch, Writable = writable, Git = git, Health = health,
            Branches = Branches(), Recent = recent, Specialists = page,
            NextOffset = Next(q.Offset, page.Length, index.Directory.Length) };
    }

    private static int? Next(int offset, int count, int total) => (long)offset + count < total ? offset + count : null;

    public object Search(string head, KnowledgeQuery q, bool expand)
    {
        var index = Index(head);
        if (q.ParentDepth != 0)
        {
            // Follow only exact inheritance edges rooted in this authorized view. Never accept
            // raw object hashes from callers, or fall back to the current parent on a missing link.
            if (!expand || q.ParentDepth is < 1 or > 32 || q.Specialist == null)
                throw AtlasProblem.Invalid("Use atlas_read with a specialist and parentDepth from 1 to 32.");
            var selected = index.Directory.SingleOrDefault(t => Names.Equals(t.Name, q.Specialist))
                ?? throw AtlasProblem.NotFound("Specialist");
            var revision = selected.Revision;
            for (var i = 0; i < q.ParentDepth; i++)
                revision = Get<Topic>(revision).ParentRevision ?? throw AtlasProblem.NotFound("Inherited revision");
            var inherited = Get<Topic>(revision);
            var records = inherited.Records.Reverse().Select(id => Get<KnowledgeRecord>(id) with
                { Id = id, Specialist = inherited.Name }).ToArray();
            var replaced = records.Select(x => x.Supersedes).OfType<string>().ToHashSet();
            var active = records.Where(r => !replaced.Contains(r.Id) && (q.Id == null || q.Id == r.Id)).ToArray();
            if (q.Id != null && active.Length == 0) throw AtlasProblem.NotFound("Inherited record");
            // Full evidence can include large documents. Expand one inherited record per page.
            var page = active.Skip(q.Offset).Take(1).ToArray();
            return new { Head = head, InheritedRevision = revision, Records = page,
                Omitted = Math.Max(0, active.Length - q.Offset - page.Length),
                NextOffset = Next(q.Offset, page.Length, active.Length) };
        }
        var words = (q.Query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 32 || q.Query?.Length > 1000) throw AtlasProblem.Invalid("Use at most 32 search terms.");
        // Walk replacement links within this exact view. Historical terms can locate the
        // active correction even when none of the old terminology survived the rewrite.
        var predecessors = new Dictionary<string,string>();
        if (words.Length > 0)
            foreach (var record in index.Records)
                if (record.Supersedes != null) predecessors[record.Id] = record.Supersedes;

        int Matches(string id) => words.Count(w => index.Search[id].Contains(w, StringComparison.OrdinalIgnoreCase));
        var hits = new List<(KnowledgeRecord Record, int Score, string Reason)>();
        foreach (var r in index.Records)
        {
            if (q.Id != null && q.Id != r.Id || q.Specialist != null && !Names.Equals(q.Specialist, r.Specialist)
                || q.Kind != null && !Names.Equals(q.Kind, r.Kind) || q.Source != null && !r.Sources.Contains(q.Source, Names)
                || !r.Active && !q.IncludeHistory && q.Id == null) continue;
            var direct = Matches(r.Id);
            var body = direct;
            if (r.Active && direct < words.Length)
            {
                // Each superseded record belongs to one chain, so this is linear even
                // with history enabled. Inactive records match their own wording only.
                var id = r.Id;
                while (predecessors.TryGetValue(id, out var previous))
                {
                    body = Math.Max(body, Matches(previous));
                    id = previous;
                }
            }
            var topic = words.Count(w => index.Topics[r.Specialist].Contains(w, StringComparison.OrdinalIgnoreCase));
            if (words.Length != 0 && body + topic == 0) continue;
            var reason = body > direct ? "superseded wording" : body > 0 ? "record" : topic > 0 ? "specialist or path" : "scope";
            hits.Add((r, body * 2 + topic, reason));
        }
        if (q.Id != null && hits.Count == 0) throw AtlasProblem.NotFound("Record");
        var results = new List<object>();
        var size = 0;
        foreach (var hit in hits.OrderByDescending(x => x.Score).ThenByDescending(x => x.Record.Active).Skip(q.Offset).Take(q.Limit))
        {
            var r = hit.Record;
            object item = expand ? r : new { r.Id, r.Specialist, r.Kind, Text = LibraryText.Clip(r.Text, 240),
                r.Active, r.Supersedes, r.Created, hit.Reason };
            size += Encoding.UTF8.GetByteCount(LibraryText.Encode(item));
            if (size > 48000 && results.Count > 0) break;
            results.Add(item);
        }
        var topicDetails = expand && q.Specialist != null
            ? index.Directory.SingleOrDefault(t => Names.Equals(t.Name, q.Specialist)) : null;
        return new { Head = head, Specialist = topicDetails, Records = results, Omitted = Math.Max(0, hits.Count - q.Offset - results.Count),
            NextOffset = Next(q.Offset, results.Count, hits.Count) };
    }

    private IEnumerable<string> Diff(string from, string to)
    {
        var a = At(from);
        var b = At(to);
        if (a.Git != b.Git) yield return $"Git {a.Git.Revision ?? "unknown"} → {b.Git.Revision ?? "unknown"}";
        foreach (var id in a.Topics.Keys.Union(b.Topics.Keys))
        {
            var old = a.Topics.GetValueOrDefault(id);
            var current = b.Topics.GetValueOrDefault(id);
            if (old == current) continue;
            var before = old == null ? null : Get<Topic>(old);
            var after = current == null ? null : Get<Topic>(current);
            var name = after?.Name ?? before!.Name;
            yield return before == null ? $"+ {name}" : after == null ? $"- {name}" : $"~ {before.Name} → {name}";
            foreach (var record in (after?.Records ?? []).Except(before?.Records ?? []))
            {
                var item = Get<KnowledgeRecord>(record);
                yield return $"+ {name} / {item.Kind} {record}" + (item.Supersedes == null ? "" : $" supersedes {item.Supersedes}");
            }
            foreach (var record in (before?.Records ?? []).Except(after?.Records ?? []))
                yield return $"- {name} / {record}";
        }
    }

    public object History(string head, KnowledgeQuery q)
    {
        var commits = Walk(head).Skip(q.Offset).Take(q.Limit + 1).Select(x =>
            new KnowledgeCommit(x.Id, x.Value.Parents, x.Value.Created, x.Value.Author, x.Value.Summary, x.Value.Git)).ToArray();
        string[] changes = q.From == null ? [] : Diff(Resolve(q.From, head), Resolve(q.To ?? head, head))
            .Skip(q.Offset).Take(q.Limit + 1).ToArray();
        return new { Head = head, Commits = commits.Take(q.Limit), Changes = changes.Take(q.Limit),
            NextOffset = Math.Max(changes.Length, commits.Length) > q.Limit ? q.Offset + q.Limit : (int?)null };
    }
}
