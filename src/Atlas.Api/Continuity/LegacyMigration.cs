using System.Text;
using Atlas.Api.Research;
using Atlas.Api.Specialists;

namespace Atlas.Api.Continuity;

/// <summary>Owner-only bridge. A curated group is evidence of organization, never of a decision.</summary>
internal static class LegacyMigration
{
    // Include only references that survived curation. A link to another group must not
    // resurrect an excluded, hidden or quarantined turn in the destination.
    private static IEnumerable<string> References(ExperienceStore store, Project project, ProjectSpecialist group)
    {
        var visible = group.TurnIds.ToHashSet(StringComparer.Ordinal);
        foreach (var id in group.TurnIds)
        {
            var turn = store.Find(id);
            yield return $"journal:{project.Id}:{id}";
            if (turn.Supersedes is { } older && visible.Contains(older))
                yield return $"journal-link:{project.Id}:{id}:supersedes:{older}";
            if (turn.Contradicts is { } other && visible.Contains(other))
                yield return $"journal-link:{project.Id}:{id}:contradicts:{other}";
        }
    }

    internal static object Import(ExperienceStore store, KnowledgeRepository repo, Project project, GitState git,
        bool dryRun, string expectedHead, string? fingerprint = null)
    {
        var head = repo.Head(project.Branch);
        if (expectedHead != head)
            throw AtlasProblem.Conflict("Knowledge changed. Review the import again.");
        var groups = store.Tree.View().Specialists;
        var candidates = groups.Where(x => x.Named && !x.Hidden).OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        var duplicateNames = candidates.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = repo.DirectoryAt(head).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = repo.Records(head).Where(x => x.Author == "owner" && x.Kind == "document")
            .SelectMany(x => x.Sources).ToHashSet(StringComparer.Ordinal);
        var conflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changes = new List<KnowledgeChange>();
        var count = 0;
        var imported = 0;
        foreach (var group in candidates)
        {
            var links = References(store, project, group).ToArray();
            var digest = LibraryText.Hash(LibraryText.Encode(new { group.Version, links }));
            var marker = $"journal-group:{project.Id}:{group.Id}:{digest}";
            if (sources.Contains(marker))
            {
                imported++;
                continue;
            }
            if (duplicateNames.Contains(group.Name) || existing.Contains(group.Name))
            {
                conflicts.Add(group.Name);
                continue;
            }

            // Keep a large group's links intact across bounded source lists in one commit.
            var chunks = links.Chunk(127).ToArray();
            for (var i = 0; i < chunks.Length; i++)
            {
                changes.Add(new KnowledgeChange(group.Name, "document",
                    $"Journal collection with {group.TurnIds.Length} source turns (part {i + 1} of {chunks.Length}).",
                    Basis: "Owner-curated project journal",
                    Limitations: "References only. Check the private journal before drawing conclusions.",
                    Sources: [marker, .. chunks[i]], Aliases: group.Aliases));
            }
            count++;
        }

        if (changes.Count > 4096)
            throw AtlasProblem.Invalid("Too many references for one import. Hide some journal groups and try again.");
        var preview = LibraryText.Hash(LibraryText.Encode(new { project.Id, project.Branch, head, changes }));
        if (!dryRun && fingerprint != null && fingerprint != preview)
            throw AtlasProblem.Conflict("Journal membership changed. Review the import again.");
        if (!dryRun && changes.Count != 0)
        {
            var request = new CheckpointRequest(head, "journal-" + preview,
                "Import curated journal references", changes.ToArray());
            head = repo.Commit(project.Branch, "owner", git, request).Head;
        }
        return new
        {
            count, skipped = groups.Length - count, head, imported, fingerprint = preview,
            unavailable = store.Tree.UnavailableReferences(), conflicts = conflicts.ToArray()
        };
    }

    // Escape headings and indent free-form content. Neither Markdown nor embedded HTML
    // supplied by the original agent should create live links or images in the export.
    private static string Title(string name)
    {
        var title = new StringBuilder();
        foreach (var c in name)
        {
            if (char.IsAscii(c) && !char.IsAsciiLetterOrDigit(c) && !char.IsWhiteSpace(c)) title.Append('\\');
            title.Append(char.IsControl(c) ? ' ' : c);
        }
        return title.ToString();
    }

    private static void Field(StringBuilder output, string label, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        output.Append("**").Append(label).AppendLine("**").AppendLine();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n')) output.Append("    ").AppendLine(line);
        output.AppendLine();
    }

    private static string Reference(string source, Project project, ExperienceStore store)
    {
        if (!source.StartsWith("journal:", StringComparison.Ordinal)) return source;
        if (source.Split(':') is not [_, var binding, var id] || binding != project.Id)
            return source + " (outside this checkout)";
        return store.HasSource(id) ? source : source + " (unavailable)";
    }

    internal static string Export(KnowledgeRepository repo, string head, Project project, ExperienceStore store)
    {
        var output = new StringBuilder("# ATLAS project knowledge\n\n");
        Field(output, "Checkpoint", head);
        var records = repo.Records(head).ToLookup(x => x.Specialist);
        foreach (var topic in repo.DirectoryAt(head))
        {
            output.Append("## ").AppendLine(Title(topic.Name)).AppendLine();
            Field(output, "Specialist revision", topic.Revision);
            Field(output, "Description", topic.Description);
            Field(output, "Parent", topic.Parent);
            Field(output, "Parent revision", topic.ParentRevision);
            Field(output, "Aliases", string.Join(", ", topic.Aliases));
            Field(output, "Paths", string.Join("\n", topic.Paths));
            foreach (var record in records[topic.Name])
            {
                output.Append("### ").Append(Title(record.Kind)).AppendLine(record.Active ? "" : " (superseded)").AppendLine();
                Field(output, "Record", $"{record.Id}  {record.Created:O}");
                Field(output, "Author", record.Author);
                Field(output, "Git revision", record.Revision);
                Field(output, "Content", record.Text);
                Field(output, "Basis", record.Basis);
                Field(output, "Limitations", record.Limitations);
                Field(output, "Supersedes", record.Supersedes);
                Field(output, "Sources", string.Join("\n", record.Sources.Select(x => Reference(x, project, store))));
            }
        }
        return output.ToString();
    }
}
