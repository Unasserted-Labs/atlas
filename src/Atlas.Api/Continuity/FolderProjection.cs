using System.Text.Json;
using Atlas.Portable;

namespace Atlas.Api.Continuity;

// Convert to the existing graph and agent views in memory. Markdown is the only persisted lesson format.
internal sealed partial class KnowledgeRepository
{
    private static string TopicFile(string id) => $"specialists/{id}.json";
    private static string LessonFile(string id) => $"records/{id}.md";
    private static (Lesson[] Lessons, Specialist[] Topics) Decode(Dictionary<string,string> files)
    {
        var records = new List<Lesson>();
        var topics = new List<Specialist>();
        foreach (var (name, file) in files)
        {
            var id = Path.GetFileNameWithoutExtension(name);
            if (name == LessonFile(id)) records.Add(Store.Parse(file, id));
            else if (name == TopicFile(id)) topics.Add(Store.ParseSpecialist(file, id));
            else if (name != $"dependencies/{id}.md") throw new InvalidDataException("Unexpected folder entry.");
        }
        Store.ValidateGraph(records, topics);
        return (records.ToArray(), topics.ToArray());
    }

    private static Snapshot ProjectFiles(Dictionary<string,string> files,
        IEnumerable<Lesson> records, IEnumerable<Specialist> specialists)
    {
        var topics = specialists.ToDictionary(t => t.Id,
            t => new Topic(t.Id, t.Name, t.Description, t.Aliases, t.Paths, t.ParentId, []));
        var items = new Dictionary<string,KnowledgeRecord>();
        var memberships = topics.Keys.ToDictionary(id => id, _ => new List<string>());
        foreach (var r in records.OrderBy(x => x.Created))
        {
            var ids = r.Specialists;
            if (ids == null || ids.Length == 0)
            {
                // A schema-one file without membership still belongs in Explorer. Never
                // rewrite it to add this inferred group merely because someone read it.
                var label = r.Scope.Trim();
                var key = HostEvent.Key(label.ToLowerInvariant());
                if (label.Length > 100) label = LibraryText.Clip(label, 80) + "-" + key[..12];
                var existing = topics.Values.FirstOrDefault(t => Names.Equals(t.Name, label));
                var id = existing?.Id ?? "scope-" + key;
                if (existing == null)
                {
                    while (topics.ContainsKey(id)) id = "scope-" + HostEvent.Key(id);
                    topics.Add(id, new(id, label, "", [], [], null, []));
                    memberships.Add(id, []);
                }
                ids = [id];
            }
            foreach (var id in ids) memberships[id].Add(r.Id);
            var sources = (r.Sources ?? []).Concat(r.Path == null ? [] : new[] { r.Path }).Distinct().ToArray();
            items.Add(r.Id, new(r.Id, topics[ids[0]].Name, r.Kind, r.Body, r.Evidence, r.Limitations, sources,
                r.Supersedes, r.Created ?? DateTime.UnixEpoch, r.Status is "accepted" or "proposed", r.Author ?? r.Origin,
                r.Revision, r.AppliesWhen, r.Check, r.Dirty, Decision: r.Key, Outcome: r.Choice, When: r.When,
                Origin: r.SourceOrigin, ReviewStatus: r.Status, Scope: r.Scope, Title: r.Title));
        }
        foreach (var (id, linked) in memberships)
            topics[id] = topics[id] with { Records = linked.ToArray() };
        return new(topics, items, files);
    }

    // Pins stored alongside a folder travel with Git. Project each one independently
    // so a qualified ID, missing fact or competing choice behaves the same over MCP.
    private static SourceView[] Dependencies(Snapshot snapshot)
    {
        var mounts = new List<SourceView>();
        foreach (var (path, file) in snapshot.Files.Where(e => e.Key.StartsWith("dependencies/")))
        {
            var alias = Path.GetFileNameWithoutExtension(path);
            var package = Store.Compose(new([], [], []), [(alias, file)]);
            var pin = package.Dependencies.Single();
            string Local(string id) => id[(id.IndexOf('#') + 1)..];
            var records = package.Lessons.Select(x => x with
            {
                Id = Local(x.Id), Supersedes = x.Supersedes == null ? null : Local(x.Supersedes),
                Specialists = x.Specialists?.Select(Local).ToArray()
            });
            var topics = package.Specialists.Select(t => t with
            {
                Id = Local(t.Id), ParentId = t.ParentId == null ? null : Local(t.ParentId)
            });
            mounts.Add(new SourceView(alias, BuildView(pin.Revision, ProjectFiles([], records, topics))));
        }
        return mounts.ToArray();
    }

    private Snapshot At(string head)
    {
        try
        {
            Dictionary<string,string> files;
            if (GitHistory.IsCommitId(head))
            {
                var packages = new Dictionary<string,string>();
                var local = new GitHistory(root).ReadLocalAt(head, packages);
                files = Collect(local, packages);
            }
            else
            {
                files = WorkingFiles();
                if (Version(files) != head) throw AtlasProblem.Conflict("Working files changed. Refresh and retry.");
            }
            var (lessons, specialists) = Decode(files);
            return ProjectFiles(files, lessons, specialists);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or ArgumentException)
        {
            throw AtlasProblem.Invalid(e is InvalidDataException ? e.Message : "Invalid ATLAS snapshot.");
        }
    }

    private static Dictionary<string,string> Files(Snapshot snapshot)
    {
        var original = snapshot.Files;
        var files = original.Where(e => e.Key.StartsWith("dependencies/")).ToDictionary();
        var links = snapshot.Lessons.Keys.ToDictionary(id => id, _ => new List<string>());
        foreach (var t in snapshot.Topics.Values)
            foreach (var member in t.Records) links[member].Add(t.Id);
        var required = snapshot.Topics.Values.Select(t => t.ParentId).OfType<string>().ToHashSet();
        // Only an owner issuing a new correction may change a reviewed file here.
        // An existing accepted correction already takes precedence in both readers.
        var replaced = snapshot.Lessons.Values
            .Where(x => x.ReviewStatus == null && x.Author == "owner" && x.Supersedes != null)
            .Select(x => x.Supersedes).ToHashSet();
        foreach (var r in snapshot.Lessons.Values)
        {
            var name = LessonFile(r.Id);
            var members = links[r.Id].ToArray();
            Lesson lesson;
            if (original.TryGetValue(name, out var prior))
            {
                lesson = Store.Parse(prior, r.Id);
                if (lesson.Specialists is { Length: > 0 } || members.Length > 1)
                {
                    var ids = lesson.Specialists ?? [];
                    lesson = lesson with { Specialists = [..ids, ..members.Except(ids)] };
                }
                if (replaced.Contains(r.Id) && lesson.Status == "accepted")
                    lesson = lesson with { Status = "superseded" };
            }
            else
            {
                var title = LibraryText.Clip(r.Text.Split('\n', 2)[0].Replace('\t', ' ').Trim(), 255);
                lesson = new(r.Id, r.Kind, r.Decision == null ? r.Specialist : "ATLAS", title, r.Text,
                    r.Basis ?? "No evidence supplied.", r.Author == "owner" ? "desktop" : "mcp",
                    replaced.Contains(r.Id) ? "superseded" : r.Author == "owner" ? "accepted" : "proposed",
                    r.Decision, r.Outcome, Revision: r.Revision, Specialists: members, Supersedes: r.Supersedes,
                    When: r.When, Sources: r.Sources, Limitations: r.Limitations, AppliesWhen: r.AppliesWhen,
                    Check: r.Check, Author: r.Author, Created: r.Created, Dirty: r.Dirty, SourceOrigin: r.Origin);
            }
            if (lesson.Specialists != null) required.UnionWith(lesson.Specialists);
            files.Add(name, Store.Render(lesson));
        }
        foreach (var t in snapshot.Topics.Values)
        {
            // A scope-only record needs no extra file until its group is referenced explicitly.
            if (!required.Contains(t.Id) && !original.ContainsKey(TopicFile(t.Id))) continue;
            files.Add(TopicFile(t.Id), Store.Render(new Specialist(t.Id,t.Name,t.Description,t.Aliases,t.Paths,t.ParentId)));
        }
        // Verify exactly the graph that another reader will open, without implicit groups.
        _ = Decode(files);
        return files;
    }
}
