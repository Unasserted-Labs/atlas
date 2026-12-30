import { useState } from 'react';
import { errorMessage, post } from './api';
import { useQuery } from './projectApi';

type Lesson = {id: string; scope: string; title: string; body: string; evidence: string; status: string;
  kind: string; key?: string; choice?: string; origin: string; path?: string; revision?: string};
type Page = {initialized: false} | {initialized: true; records: Lesson[]; total: number};

export function PortableLessons({base, root}: {base: string; root: string}) {
  const [open, setOpen] = useState(false);
  return <section aria-label="Portable expertise" style={{overflowWrap: 'anywhere'}}>
    <h2>Portable expertise</h2>
    <p>Work with Markdown in <code>{root}/.atlas</code>. These files travel with the project.
      The managed library and its Codex permissions stay separate.</p>
    {open ? <Browser base={base + '/portable'}/> :
      <button className="button secondary" onClick={() => setOpen(true)}>Open portable expertise</button>}
  </section>;
}

function Browser({base}: {base: string}) {
  const [search, setSearch] = useState('');
  const [offset, setOffset] = useState(0);
  const [revision, refresh] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const {data, error: loadError} = useQuery<Page>(base + '/open', {search, offset}, revision);
  async function save(form?: HTMLFormElement) {
    setBusy(true); setError(''); setNotice('');
    try {
      if (form) {
        const fields = Object.fromEntries(new FormData(form));
        if (!fields.key) delete fields.key;
        if (!fields.choice) delete fields.choice;
        const draft = await post<Lesson>(base + '/propose', fields);
        setNotice('Saved ' + draft.id + ' as a proposal. Review the file before committing.');
        setSearch(draft.id); setOffset(0);
      } else {
        const result = await post<{history: string; warning?: string}>(base + '/init');
        setNotice((result.history === 'created' ? 'Created local Git history.' : 'Reused existing Git history.') +
          ' Review the generated files before sharing. ' + (result.warning ?? ''));
      }
      refresh(n => n + 1);
    } catch (failure) { setError(errorMessage(failure)); }
    finally { setBusy(false); }
  }
  return <div className="form-fields">
    <div><button className="sp-chip" disabled={busy} onClick={() => refresh(n => n + 1)}>Reload files</button></div>
    {(error || loadError) && <p role="alert">{error || loadError}</p>}
    {notice && <p role="status">{notice}</p>}
    {!data && !loadError && <p>Reading portable files…</p>}
    {data && !data.initialized && <>
      <p>Initialize this trusted folder with .atlas/ and a pointer in AGENTS.md and any existing CLAUDE.md.
        This reuses Git or creates a local repository with an initial metadata commit. No private lessons are copied.</p>
      <div><button className="button primary" disabled={busy} onClick={() => void save()}>Initialize .atlas</button></div>
    </>}
    {data?.initialized && <>
      <form className="sp-actions" onSubmit={event => {
        event.preventDefault(); setSearch(String(new FormData(event.currentTarget).get('term'))); setOffset(0);
      }}>
        <input key={search} name="term" aria-label="Find portable lessons" placeholder="Find portable lessons"
          defaultValue={search} maxLength={256}/>
        <button className="button secondary">Search files</button>
        {search && <button type="button" className="sp-chip" onClick={() => {setSearch(''); setOffset(0);}}>Clear search</button>}
      </form>
      <small>{data.total} matching records · All statuses included. Check scope, evidence and conflicts before use.</small>
      {data.records.map(row => <details key={row.id}>
        <summary>{row.title} · {row.status}</summary>
        <small>{row.scope} · {row.kind} · {row.origin} · <code>{row.id}</code></small>
        <p style={{whiteSpace: 'pre-wrap'}}>{row.body}</p>
        {row.key && <p>{row.key} = {row.choice}</p>}
        <p>Evidence · {row.evidence}</p>
        {row.path && <code>{row.path} {row.revision}</code>}
      </details>)}
      <div className="sp-actions">
        {offset > 0 && <button className="sp-chip" onClick={() => setOffset(offset - 20)}>Previous records</button>}
        {offset + 20 < data.total && <button className="sp-chip" onClick={() => setOffset(offset + 20)}>Next records</button>}
      </div>
      <details>
        <summary>Propose a decision</summary>
        <form className="form-fields" onSubmit={e => {e.preventDefault(); void save(e.currentTarget);}}>
          <p>Use a new ID. Include only information safe for everyone with access to this project.</p>
          <label>Record ID<input name="id" required maxLength={80} placeholder="lowercase-with-hyphens"/></label>
          <label>Scope<input name="scope" required maxLength={256}/></label>
          <label>Decision title<input name="title" required maxLength={256}/></label>
          <label>Reason and limits<textarea name="body" required maxLength={4096}/></label>
          <label>Evidence<input name="evidence" required maxLength={1024}/></label>
          <details><summary>Identify a competing choice</summary>
            <p>For a reversal, cite the old record, reuse its scope and decision key, and give a different choice.</p>
            <label>Decision key<input name="key" maxLength={256}/></label>
            <label>Choice<input name="choice" maxLength={256}/></label>
          </details>
          <div><button className="button primary" disabled={busy}>Save proposal</button></div>
        </form>
      </details>
    </>}
  </div>;
}
