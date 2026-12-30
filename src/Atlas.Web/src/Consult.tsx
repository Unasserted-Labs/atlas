import { useState } from 'react';
import { errorMessage } from './api';
import type { Catalog } from './Specialists';
import { useQuery } from './projectApi';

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

export function FolderConsult({base, refresh}: {base: string; refresh: number}) {
  const {data, error} = useQuery<Catalog>(base + '/catalog', {}, refresh);
  const [query, ask] = useState<{task: string; facts: Record<string,string>; specialist?: string}>();
  const [invalid, fail] = useState('');
  const [revision, retry] = useState(0);
  return <main className="timeline-scroll">
    <div className="folder-history paper">
      <h1>Consult this folder</h1>
      <p>Search accepted records and pinned dependencies. Enter only confirmed facts, one name=value per line.</p>
      <form className="form-fields connect-form" onChange={() => {ask(undefined); fail('');}} onSubmit={e => {
        e.preventDefault();
        const form = new FormData(e.currentTarget);
        try {
          ask({task: String(form.get('task')).trim(), facts: readFacts(String(form.get('facts'))),
            specialist: String(form.get('specialist') || '') || undefined});
          retry(n => n + 1);
        } catch (err) {fail(errorMessage(err));}
      }}>
        <label>Task<input name="task" required maxLength={1000} placeholder="Choose a booking policy"/></label>
        <label>Specialist<select name="specialist">
          <option value="">All specialists</option>
          {data?.specialists.map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
        </select></label>
        <label>Known facts, one per line<textarea name="facts" rows={3} placeholder={'layout=classroom\nvenue=indoor'}/></label>
        <div><button className="button primary">Get guidance</button></div>
        {(error || invalid) && <p role="alert">{invalid || error}</p>}
      </form>
      {query && <FolderResults base={base} query={query} key={revision}/>}
    </div>
  </main>;
}

function FolderResults({base, query}: {base: string; query: object}) {
  const {data, error} = useQuery<{context:string}>(base + '/consult', query);
  if (error) return <p role="alert">{error}</p>;
  if (!data) return <p role="status">Checking guidance…</p>;
  return <section aria-label="Consultation results">
    <h2>Guidance</h2>
    <pre>{data.context || 'No matching accepted guidance for these facts.'}</pre>
  </section>;
}
