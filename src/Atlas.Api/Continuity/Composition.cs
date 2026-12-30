namespace Atlas.Api.Continuity;

internal sealed partial class KnowledgeRepository
{
    private sealed record SourceView(string Alias, View Index)
    {
        public bool Local => Alias == "local";
        public string Prefix => $"{Alias}@{Index.Head}#";

        public KnowledgeRecord Qualify(KnowledgeRecord record) => Local ? record : record with
        {
            Id = Prefix + record.Id,
            Supersedes = record.Supersedes == null ? null : Prefix + record.Supersedes,
            // Evidence in the publisher's checkout cannot be checked against the consumer's files.
            MissingSources = null, SourceChanged = null
        };
    }

    private static string DecisionGroup(KnowledgeRecord r) => r.Scope + "\n" + r.Decision;

    private sealed record Candidate(SourceView Source, KnowledgeRecord Record, int Rank, string Reason);
    private sealed record DecisionState(string Status, string[]? Missing, Candidate[] Related);

    private static DecisionState Adjudicate(string decision, SourceView[] sources, Dictionary<string, string> facts)
    {
        // Look beyond lexical matches and page boundaries. An exception need not repeat the original wording.
        var claims = sources.SelectMany(s => s.Index.Decisions[decision].Select(r =>
            new Candidate(s, Applicability.Evaluate(r, facts), 0, "same decision")))
            .Where(x => x.Record.Status != "excluded").ToArray();
        var outcomes = claims.Where(x => x.Record.Status == "applicable")
            .Select(x => x.Record.Outcome!).ToHashSet(Names);
        if (outcomes.Count > 1) return new("conflict", null, claims);
        var missing = claims.Where(x => !outcomes.Contains(x.Record.Outcome!))
            .SelectMany(x => x.Record.MissingFacts ?? []).Distinct(Names).Order(Names).ToArray();
        return missing.Length > 0 ? new("needsFacts", missing, claims) : new("applicable", null, claims);
    }

    // Consolidate identical assertions at read time only. A new limitation, check, scope or distinct
    // source is material. Never count copies (including copies of a fork) as independent votes.
    private static string AssertionKey(KnowledgeRecord r)
    {
        return LibraryText.Encode(new
        {
            Context = r.Scope?.ToUpperInvariant(), r.ReviewStatus, r.Origin, Decision = r.Decision?.ToUpperInvariant(), Outcome = r.Outcome?.ToUpperInvariant(),
            r.Kind, r.Text, r.AppliesWhen, r.Basis, r.Check, r.Limitations, r.Revision, r.Dirty,
            Sources = r.Sources.Order(StringComparer.Ordinal),
            Scope = r.When?.OrderBy(k => k.Key, Names).Select(k => new
            {
                Key = k.Key.ToUpperInvariant(), Values = k.Value.Select(v => v.ToUpperInvariant()).Order(StringComparer.Ordinal)
            })
        });
    }

    private static IEnumerable<Candidate> Hits(SourceView[] sources, KnowledgeQuery query,
        Dictionary<string, string> facts, bool inspect)
    {
        var hits = new List<Candidate>();
        var qualified = query.Specialist == null ? null :
            sources.FirstOrDefault(s => query.Specialist.StartsWith(s.Prefix, StringComparison.Ordinal));
        foreach (var source in sources)
        {
            var q = query;
            if (q.Id is { } id)
            {
                if (id.StartsWith(source.Prefix, StringComparison.Ordinal)) q = q with { Id = id[source.Prefix.Length..] };
                else if (!source.Local || id.Contains('#')) continue;
            }
            if (q.Specialist is { } specialist)
            {
                if (qualified == source)
                    q = q with { Specialist = specialist[source.Prefix.Length..] };
                else if (qualified != null) continue;

            }
            int rank = 0;
            foreach (var hit in Rank(source.Index, ref q, inspect, allowMissingParent: true))
            {
                var r = Applicability.Evaluate(hit.Record, facts);
                if (r.Status == "excluded" && !inspect && !query.IncludeHistory) continue;
                hits.Add(new(source, r, rank++, hit.Reason));
            }
        }
        if (query.Id != null && hits.Count == 0) throw AtlasProblem.NotFound("Record");
        if (query.ParentDepth != 0 && hits.Count == 0) throw AtlasProblem.NotFound("Parent specialist");

        var decisions = new Dictionary<string, DecisionState>(Names);
        var expanded = new HashSet<string>(Names);
        var seen = new HashSet<string>();
        // Interleave per-source ranks. BM25 scores from independent corpora are not on a common scale.
        // Keep a relevant clarification ahead of incidental matches that happen to have all facts.
        foreach (var hit in hits.OrderBy(h => h.Rank).ThenBy(h => h.Record.Status == "needsFacts"))
        {
            var r = hit.Record;
            if (r.ReviewStatus == "proposed" || r.Decision == null || !r.Active || r.Status == "excluded")
            {
                if (inspect || query.IncludeHistory || seen.Add(AssertionKey(r))) yield return hit;
                continue;
            }
            var group = DecisionGroup(r);
            if (!decisions.TryGetValue(group, out var state))
                decisions.Add(group, state = Adjudicate(group, sources, facts));
            var surfaceAlternatives = !inspect && !query.IncludeHistory && query.Specialist == null &&
                query.Kind == null && query.Source == null && state.Status != "applicable";
            if (surfaceAlternatives && !expanded.Add(group)) continue;
            foreach (var c in surfaceAlternatives ? state.Related.Prepend(hit) : [hit])
            {
                var record = c.Record;
                if (!inspect && !query.IncludeHistory && !seen.Add(AssertionKey(record))) continue;
                if (state.Status == "needsFacts")
                    record = record with { Status = state.Status, MissingFacts = state.Missing };
                else if (state.Status == "conflict" && record.Status == "applicable")
                    record = record with { Status = state.Status };
                yield return c with { Record = record };
            }
        }
    }

    private object Compose(Dictionary<string,object?> page, View local, Project project, GitState? git, string operation,
        KnowledgeQuery q, IReadOnlySet<string>? roots, MountedStore[] attachments)
    {
        var facts = Applicability.Facts(q.Facts);
        var sorted = attachments.OrderBy(a => a.Alias, StringComparer.Ordinal).ToArray();
        var composition = LibraryText.Hash(LibraryText.Encode(new
        {
            project.Id, project.GrantVersion, local.Head, SourceRevision = git?.Revision,
            operation, q.Query, RecordId = q.Id, q.Specialist, q.Source, q.Kind, q.IncludeHistory, q.ParentDepth,
            Stores = sorted.Select(s => new { s.Alias, s.Pin }),
            Facts = facts.OrderBy(f => f.Key, Names)
        }));
        if ((q.Composition != null && composition != q.Composition) ||
            ((q.Offset > 0 || q.Part > 0) && q.Composition == null))
            throw AtlasProblem.Conflict("Changed or missing composition. Restart at page one with current access and the same facts.");
        page["composition"] = composition;
        SourceView[] sources = [new("local", local), ..local.Pins, ..sorted.Select(s => new SourceView(s.Alias, s.Repository.Index(s.Pin)))];
        if (sources.Select(s => s.Alias).Distinct(Names).Count() != sources.Length)
            throw AtlasProblem.Conflict("Duplicate specialist alias. Rename a dependency or remove the private attachment.");
        // Like portable context, withhold a disputed recommendation even if its proposed
        // alternative uses different search terms or would fall outside the result budget.
        var pending = operation != "context" ? null : sources.SelectMany(s => s.Index.Records
            .Where(r => r.Active && r.ReviewStatus == "proposed" && r.Decision != null &&
                Applicability.Evaluate(r, facts).Status != "excluded")
            .Select(s.Qualify)).ToLookup(DecisionGroup, Names);
        object Present(Candidate hit)
        {
            var r = hit.Source.Qualify(hit.Record);
            if (operation == "inspect")
                return hit.Source.Local ? Details(r, project.Root, git?.Revision, roots) : r;
            if (pending != null)
            {
                if (r.ReviewStatus == "proposed") return Pending(r);
                if (r.Decision != null && pending[DecisionGroup(r)].FirstOrDefault(d => !Names.Equals(d.Outcome, r.Outcome))
                    is { } alternative) return Pending(alternative);
            }
            var text = r.Status == "needsFacts" ? "Establish missing facts before choosing." :
                LibraryText.Clip(r.Text, operation == "context" ? 320 : 240);
            return new
            {
                r.Id, Store = hit.Source.Alias, r.Specialist, r.Kind, r.Active, r.Status, r.ReviewStatus,
                r.Decision, r.Outcome, r.When, r.MissingFacts, Text = text, hit.Reason,
                r.AppliesWhen, r.Limitations, r.Check, r.Origin,
                SourceChanged = !hit.Source.Local || git?.Revision == null || r.Revision == null
                    ? (bool?)null : git.Revision != r.Revision
            };
        }
        var hits = Hits(sources, q, facts, operation == "inspect");
        return Pack(page, "records", hits.Skip(q.Offset).Select(Present), q);
    }
}
