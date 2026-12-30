using Atlas.Portable;

// One normalized event per invocation. The host owns context, consent and any model calls.
// This ingress cannot accept a lesson, run a command or choose another folder.
internal sealed record AgentEvent(string Kind, string? Id = null, string? Task = null, Lesson? Proposal = null)
{
    public object Handle(Query query, Contributions changes, Events signals, Action? preparePending)
    {
        switch (this)
        {
            case { Kind: "start", Id: null, Proposal: null }:
                return new { context = query.Context(Task ?? "", 4096), pending = signals.Pending() };
            case { Kind: "stop", Id: null, Task: null, Proposal: null }:
                var pending = signals.Pending();
                return new { pending, instruction = pending.Count > 0 ? Guidance.Checkpoint : null };
            case { Kind: not ("start" or "stop" or "propose" or "skip"), Id: { } id, Task: null, Proposal: null }:
                preparePending?.Invoke();
                return signals.Observe(Kind, id);
            case { Kind: "propose", Id: { } turn, Task: null, Proposal: { } draft }:
                Store.ValidateId(turn);
                if (draft.EventId != null && draft.EventId != turn)
                    throw new InvalidDataException("Proposal and event IDs differ.");
                var proposed = draft with { EventId = turn };
                var submitted = changes.Contribute(proposed);
                // Durable first. Retries of this exact proposal are idempotent.
                signals.Acknowledge(turn);
                return new { id = submitted.Id, version = Store.Version(submitted), status = submitted.Status };
            case { Kind: "skip", Id: { } skip, Task: null, Proposal: null }:
                signals.Acknowledge(skip);
                return new { handled = skip };
            default:
                throw new InvalidDataException("Invalid host event. Provide a kind and only its required fields.");
        }
    }
}
