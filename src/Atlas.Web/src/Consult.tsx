import { useState } from 'react';
import { errorMessage } from './api';
import { useQuery, type Entry, type Page } from './projectApi';

type Brief = Pick<Entry, 'id' | 'specialist' | 'text' | 'origin' | 'decision' | 'appliesWhen' | 'limitations' | 'check'> & {
  store?: string; status?: string; missingFacts?: string[]; truncated?: boolean;
};
interface Request { task: string; facts: Record<string, string>; composition?: string; offset: number }
interface Response extends Page { records: Brief[]; composition?: string }

function readFacts(value: string) {
  const names = new Set<string>();
  const pairs = value.split('\n').map(line => line.trim()).filter(Boolean).map(line => {
    const eq = line.indexOf('=');
    const key = line.slice(0, eq).trim();
    const v = line.slice(eq + 1).trim();
    if (eq <= 0 || !key || !v || names.has(key.toLowerCase()))
      throw new Error('Use one name=value per line. Each name must be unique.');
    names.add(key.toLowerCase());
    return [key, v];
  });
  return Object.fromEntries(pairs);
}

function Results({base, pin, query, move}: {
  base: string; pin: string; query: Request; move: (q: Request) => void;
}) {
  const {data, error} = useQuery<Response>(base + '/consult', {pin, ...query});
  if (error) return <p role="alert">{error}</p>;
  if (!data) return <p role="status">Checking guidance…</p>;
  return <div aria-label="Consultation results" role="region">
    {data.records.length === 0 && <p>No matching guidance for these facts.</p>}
    {data.records.map(r => <article key={r.id} className="knowledge-record">
      <small>{r.store || 'local'} · {r.specialist} {r.decision && ' · ' + r.decision}</small>
      {r.status === 'conflict' && <p role="alert">Conflicting guidance. Resolve the disagreement before acting.</p>}
      {r.status === 'needsFacts' && <p role="status">Missing facts · {r.missingFacts?.join(', ') || 'Inspect this record'}</p>}
      {r.truncated ? <p>Preview too large. Use atlas_inspect with this ID.</p> :
        r.status !== 'needsFacts' && <>
          <p>{r.text}</p>
          {r.appliesWhen && <p>{r.appliesWhen}</p>}
          {r.limitations && <p>{r.limitations}</p>}
          {r.check && <p>Verify · {r.check}</p>}
        </>}
      <small>{r.origin && r.origin + ' · '}<code>{r.id}</code></small>
    </article>)}
    {data.nextOffset != null && <button className="sp-chip" onClick={() =>
      move({...query, composition: data.composition, offset: data.nextOffset!})}>Next results</button>}
  </div>;
}

export function Consult({base, pin}: {base: string; pin: string}) {
  const [revision, setRevision] = useState(0);
  const [query, setQuery] = useState<Request>();
  const [error, setError] = useState('');
  return <details className="knowledge-record">
    <summary>Consult project and attached specialists</summary>
    <form className="form-fields" onChange={() => {setQuery(undefined); setError('');}} onSubmit={event => {
      event.preventDefault();
      const form = new FormData(event.currentTarget);
      try {
        const facts = readFacts(String(form.get('facts')));
        setRevision(n => n + 1); // The owner may have changed attachments in another tab.
        setQuery({task: String(form.get('task')).trim(), facts, offset: 0});
      } catch (e) {setError(errorMessage(e));}
    }}>
      <label>Task<input required name="task" maxLength={1000} placeholder="Choose a tray flyout"/></label>
      <label>Known facts, one per line<textarea name="facts" rows={2} placeholder={'platform=windows\ncontent=commands'}/></label>
      <small>Include only confirmed facts. Lessons below this panel belong to the local project.</small>
      <button className="button secondary">Consult</button>
    </form>
    {error && <p role="alert">{error}</p>}
    {query && <Results key={revision} {...{base, pin, query}} move={setQuery}/>}
  </details>;
}
