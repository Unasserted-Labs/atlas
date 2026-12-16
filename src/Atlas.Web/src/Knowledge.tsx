import { useRef, useState } from 'react';
import { Download, FilePlus2, FolderTree, GitBranch, GitCompare, GitFork, GitMerge, Import, Plus, Search } from 'lucide-react';
import { Modal } from './Dialogs';
import { errorMessage, post, request } from './api';
import { kinds, short, time, useQuery, type Entry, type History, type Overview, type ProjectSetup, type Records, type Specialist } from './projectApi';

interface Workspace { base: string; data: Overview; locked: boolean; refresh: () => void }

function Pager({offset, next, step, move}: {offset: number; next?: number | null; step: number; move: (v: number) => void}) {
  if (offset === 0 && next == null) return null;
  return <div className="sp-actions pager">
    <button className="sp-chip" disabled={!offset} onClick={() => move(Math.max(0,offset - step))}>Previous</button>
    <small>Page {Math.floor(offset/step) + 1}</small>
    <button className="sp-chip" disabled={next == null} onClick={() => move(next!)}>Next</button>
  </div>;
}

function Directory({base, data, selected, select}: {
  base: string; data: Overview; selected: string; select: (name: string) => void;
}) {
  const [offset, setOffset] = useState(0);
  const {data: page, error} = useQuery<Overview>(base + '/open', {pin: data.head, offset, limit: 12});
  const topics = page?.specialists ?? [];
  const children = (name?: string): React.ReactNode => topics.filter(t => name ? t.parent === name :
    !t.parent || !topics.some(p => p.name === t.parent)).map(t =>
    <li key={t.name}>
      <button aria-pressed={selected === t.name} onClick={() => select(t.name)} title={t.description}>
        <span>{!name && t.parent && <small>{t.parent} / </small>}{t.name}</span><small>{t.count}</small>
      </button>
      {topics.some(child => child.parent === t.name) && <ul>{children(t.name)}</ul>}
    </li>);
  return <aside className="project-directory" aria-label="Specialist directory">
    <h2 className="kicker">Specialists</h2>
    <button aria-pressed={!selected} onClick={() => select('')}><span>All records</span></button>
    {error && <p role="alert">{error}</p>}
    <ul>{children()}</ul>
    <Pager offset={offset} next={page?.nextOffset} step={12} move={setOffset}/>
  </aside>;
}

export function Knowledge({base, data, locked, refresh, setup}: Workspace & {setup: () => void}) {
  const [offset, setOffset] = useState(0);
  const [specialist, setSpecialist] = useState('');
  const [filters, setFilters] = useState<{query?: string; kind?: string; includeHistory?: boolean}>({});
  const [checking, setChecking] = useState<Entry>();
  const [editing, setEditing] = useState<Entry | 'new'>();
  const [reviewImport, setReviewImport] = useState(false);
  const {data: result, error} = useQuery<Records>(base + '/find', {
    pin: data.head, offset, limit: 12, specialist: specialist || undefined, ...filters
  });
  const select = (name: string) => {setSpecialist(name); setOffset(0);};
  return <>
    <div className="sp-actions knowledge-actions">
      {!locked && <>
        <button className="button primary" onClick={() => setEditing('new')}><Plus size={15}/>Add record</button>
        <button className="sp-chip" onClick={() => setReviewImport(true)}><Import size={14}/>Import journal groups</button>
      </>}
      {data.head !== 'empty' && <a className="sp-chip" download="ATLAS.md" href={'/api' + base + '/export?pin=' + encodeURIComponent(data.head)}>
        <Download size={14}/>Export Markdown</a>}
    </div>
    {data.head === 'empty' ? <div className="empty-knowledge">
      <FilePlus2 size={30}/><h2>No checkpoints on this branch</h2>
      <p>Save a decision or import a Markdown document with Add record. Codex can contribute when you enable writes in Project settings.</p>
      <button className="button secondary" onClick={setup}>Check connection</button>
    </div> :
      <div className="knowledge-layout">
        <Directory {...{base, data, selected: specialist, select}}/>
        <div>
          <form className="sp-actions knowledge-search" onSubmit={event => {
            event.preventDefault();
            const form = new FormData(event.currentTarget);
            setFilters({query: String(form.get('query')).trim() || undefined, kind: String(form.get('kind')) || undefined,
              includeHistory: form.has('history')});
            setOffset(0);
          }}>
            <input aria-label="Search knowledge" name="query" type="search" placeholder="Text, aliases or paths"/>
            <select name="kind" aria-label="Filter by kind"><option value="">All kinds</option>{kinds.map(k => <option key={k}>{k}</option>)}</select>
            <button className="button secondary"><Search size={14}/>Search</button>
            <label className="checkbox-field"><input name="history" type="checkbox"/>Include superseded records</label>
          </form>
          {specialist && <h2>{specialist}</h2>}
          {error ? <p role="alert">{error}</p> : !result ? <p role="status">Reading checkpoint…</p> :
            !result.records.length ? <p>No matching records at this checkpoint.</p> : <>
              {result.records.map(entry => <article key={entry.id} className="knowledge-record">
                <div className="sp-actions"><strong>{entry.kind}</strong><small>{entry.specialist}{!entry.active && ' · Superseded'}</small></div>
                <p>{entry.text}</p>
                <button className="sp-chip" onClick={() => setChecking(entry)}>View evidence</button>
              </article>)}
              <Pager offset={offset} next={result.nextOffset} step={12} move={setOffset}/>
            </>}
        </div>
      </div>}
    {checking && <Evidence base={base} pin={data.head} id={checking.id} close={() => setChecking(undefined)}
      correct={locked ? undefined : entry => {setChecking(undefined); setEditing(entry);}}/>}
    {editing && <RecordEditor base={base} initial={editing === 'new' ? undefined : editing} topics={data.specialists}
      selected={specialist} head={data.head} close={() => setEditing(undefined)} refresh={refresh}/>}
    {reviewImport && <ImportPreview base={base} head={data.head} close={() => setReviewImport(false)} refresh={refresh}/>}
  </>;
}

function Evidence({base, pin, id, close, correct}: {
  base: string; pin: string; id: string; close: () => void; correct?: (entry: Entry) => void;
}) {
  const [selected, setSelected] = useState(id);
  const {data, error} = useQuery<Records>(base + '/read', {pin, id: selected});
  const record = data?.records.find(r => r.id === selected);
  const [source, setSource] = useState<{prompt?: string; answer?: string}>();
  const [missing, setMissing] = useState('');
  const [busy, setBusy] = useState(false);
  function goTo(next: string) { setSelected(next); setSource(undefined); setMissing(''); }
  return <Modal title="Record evidence" onClose={close}>
    <div className="form-fields">
      {record ? <>
        <div><strong>{record.specialist} · {record.kind}</strong>
          <p>{time(record.created)}{!record.active && ' · Superseded'}</p>
          <small>Record <code>{record.id}</code></small>
          <p>{record.author}{record.revision && ' · Git ' + short(record.revision)}</p></div>
        <p className="sp-original">{record.text}</p>
        {record.basis && <div><strong>Basis</strong><p>{record.basis}</p></div>}
        {record.limitations && <div><strong>Limitations</strong><p>{record.limitations}</p></div>}
        {record.sources.length > 0 && <div><strong>Sources</strong>{record.sources.map(s => {
          const link = /^journal:([a-f0-9]{32}):([a-f0-9]{32})$/.exec(s);
          return link && base === '/projects/' + link[1] ?
            <button className="sp-chip" key={s} disabled={busy} onClick={async () => {
              setBusy(true); setSource(undefined); setMissing('');
              try {setSource(await request(base + '/turns/' + link[2]));}
              catch {setMissing('Journal evidence is unavailable.');} finally {setBusy(false);}
            }}>Journal turn · {short(link[2])}</button> : <p key={s}>{s}</p>;
        })}</div>}
        {missing && <p role="alert">{missing}</p>}
        {source && <div><p className="sp-original">{source.prompt}</p><p className="sp-original">{source.answer}</p></div>}
        <div className="sp-actions">
          {record.supersedes && <button className="sp-chip" disabled={busy} onClick={() => goTo(record.supersedes!)}>Previous record</button>}
          {id !== selected && <button className="sp-chip" disabled={busy} onClick={() => goTo(id)}>Return to selection</button>}
          {correct && record.active && <button className="button secondary" onClick={() => correct(record)}>Correct record</button>}
        </div>
      </> : error || data ? <p role="alert">{error || 'Record unavailable.'}</p> : <p role="status">Reading evidence…</p>}
    </div>
  </Modal>;
}

interface DialogProps { base: string; head: string; close: () => void; refresh: () => void }
function RecordEditor({base, head, topics, selected, initial, close, refresh}: DialogProps & {
  topics: Specialist[]; selected: string; initial?: Entry;
}) {
  const [text, setText] = useState('');
  const [kind, setKind] = useState(initial ? 'correction' : 'decision');
  const [sources, setSources] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const retry = useRef({payload: '', key: ''});
  const lines = (source: string) => source.split('\n').map(s => s.trim()).filter(Boolean);
  return <Modal title={initial ? 'Correct record' : 'Add knowledge'} onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault(); setBusy(true); setError('');
      const f = new FormData(event.currentTarget);
      const change = {
        specialist: f.get('specialist'), kind, text, supersedes: initial?.id, sources: lines(sources),
        basis: f.get('basis'), limitations: f.get('limitations'), parent: f.get('parent') || undefined,
        description: f.get('description') || undefined, renameTo: f.get('renameTo') || undefined,
        aliases: f.get('aliases') ? lines(String(f.get('aliases'))) : undefined,
        paths: f.get('paths') ? lines(String(f.get('paths'))) : undefined
      };
      const payload = {expectedHead: head, summary: f.get('summary'), changes: [change]};
      const json = JSON.stringify(payload);
      if (retry.current.payload !== json) retry.current = {payload: json, key: crypto.randomUUID()};
      try {
        await post(base + '/checkpoint', {...payload, retryKey: retry.current.key});
        refresh();
      } catch (e) {setError(errorMessage(e)); setBusy(false);}
    }}>
      <label>Specialist<input data-autofocus name="specialist" list="project-topics" maxLength={100} placeholder="Choose or name a specialist"
        required defaultValue={initial?.specialist ?? selected} readOnly={!!initial}/></label>
      <datalist id="project-topics">{topics.map(t => <option key={t.name}>{t.name}</option>)}</datalist>
      {initial ? <p>Replaces “{initial.text.slice(0,160)}”</p> :
        <label>Record type<select aria-label="Record type" value={kind} onChange={e => setKind(e.target.value)}>
          {kinds.filter(k => k !== 'correction').map(k => <option key={k}>{k}</option>)}
        </select></label>}
      {kind === 'document' && <label>Import Markdown (optional)<input type="file" accept=".md,.markdown,text/markdown" onChange={async e => {
        const file = e.target.files?.[0];
        if (!file) return;
        setError(''); setBusy(true);
        try {
          if (file.size > 128000) throw new Error('Choose a document under 32,000 characters.');
          const body = await file.text();
          if (body.length > 32000) throw new Error('Choose a document under 32,000 characters.');
          setText(body); setSources(file.name);
        } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
      }}/></label>}
      <label>Record text<textarea value={text} onChange={e => setText(e.target.value)} rows={4} maxLength={32000} required/></label>
      <label>Sources, one per line<textarea value={sources} onChange={e => setSources(e.target.value)} rows={2}/></label>
      <label>Basis<input name="basis" maxLength={1000}/></label>
      <label>Limitations<input name="limitations" maxLength={1000}/></label>
      <details>
        <summary>Update specialist details</summary>
        <div className="form-fields">
          <small>Leave fields blank to keep existing values. Entered lists replace previous values.</small>
          <label>Rename to<input name="renameTo" maxLength={100}/></label>
          <label>Parent specialist<input name="parent" list="project-topics" maxLength={100}/></label>
          <label>Description<input name="description" maxLength={1000}/></label>
          <label>Aliases, one per line<textarea name="aliases" rows={2}/></label>
          <label>Paths, one per line<textarea name="paths" rows={2}/></label>
        </div>
      </details>
      <label>Checkpoint summary<input name="summary" maxLength={1000}/></label>
      {error && <p role="alert">{error}</p>}
      <button className="button primary" disabled={busy}>Save checkpoint</button>
    </form>
  </Modal>;
}

function ImportPreview({base, head, close, refresh}: DialogProps) {
  const {data, error} = useQuery<{count: number; skipped: number; conflicts: string[]; unavailable: number; fingerprint: string}>(
    base + '/import', {dryRun: true, expectedHead: head});
  const [busy, setBusy] = useState(false);
  const [failure, setFailure] = useState('');
  return <Modal title="Review journal import" onClose={() => {if (!busy) close();}}>
    <div className="form-fields">
      <p>Import names, aliases and references for visible groups you curated. Raw conversations stay in the private journal.</p>
      {data && <>
        <p>{data.count} ready · {data.skipped} skipped · {data.unavailable} unavailable references</p>
        {data.conflicts.length > 0 && <p>Resolve duplicate names before importing these groups — {data.conflicts.join(', ')}</p>}
        <button className="button primary" disabled={!data.count || busy} onClick={async () => {
          setBusy(true);
          try {await post(base + '/import', {dryRun: false, expectedHead: head, fingerprint: data.fingerprint}); refresh();}
          catch (e) {setFailure(errorMessage(e)); setBusy(false);}
        }}>Import references</button>
      </>}
      {(error || failure) && <p role="alert">{error || failure}</p>}
    </div>
  </Modal>;
}

export function HistoryPanel({base, data, inspect}: Pick<Workspace, 'base' | 'data'> & {inspect: (id: string) => void}) {
  const [offset, setOffset] = useState(0);
  const [comparison, setComparison] = useState<{from: string; to: string}>();
  const {data: history, error} = useQuery<History>(base + '/history', {pin: data.head, offset, limit: 12});
  return <div className="checkpoint-history">
    {error && <p role="alert">{error}</p>}
    {history?.commits.length === 0 && <p>No checkpoints on this branch yet.</p>}
    {history?.commits.map(commit => <article key={commit.id}>
      <div className="sp-actions"><strong>{commit.summary}</strong>
        <code title={commit.id}>{short(commit.id)}</code></div>
      <small>{time(commit.created)} · {commit.author}
        {commit.git?.revision && ' · Git ' + short(commit.git.revision)}
        {commit.git?.dirty && ' · Modified'}</small>
      {commit.parents.length > 0 && <p>Based on {commit.parents.map(short).join(' + ')}</p>}
      <div className="sp-actions">
        <button className="sp-chip" onClick={() => inspect(commit.id)}>Inspect checkpoint</button>
        <button className="sp-chip" onClick={() => setComparison({from: commit.parents[0] || 'empty', to: commit.id})}>
          <GitCompare size={14}/>View changes</button>
        {commit.id !== data.head && <button className="sp-chip" onClick={() => setComparison({from: commit.id, to: data.head})}>
          Compare with current</button>}
      </div>
    </article>)}
    <Pager offset={offset} next={history?.nextOffset} step={12} move={setOffset}/>
    {comparison && <Comparison base={base} head={data.head} {...comparison} close={() => setComparison(undefined)}/>}
  </div>;
}

function Comparison({base, head, from, to, close}: Pick<DialogProps,'base'|'head'|'close'> & {from: string; to: string}) {
  const [offset, setOffset] = useState(0);
  const {data, error} = useQuery<History>(base + '/history', {pin: head, from, to, offset, limit: 24});
  return <Modal title="Checkpoint changes" subtitle={short(from) + ' → ' + short(to)} onClose={close}>
    {error && <p role="alert">{error}</p>}
    {data && <>
      {!data.changes.length && <p>No changes.</p>}
      {data.changes.map((line, index) => <pre key={index}>{line}</pre>)}
      <Pager offset={offset} next={data.changes.length < 24 ? null : data.nextOffset} step={24} move={setOffset}/>
    </>}
  </Modal>;
}

export function Branches({base, data, locked, connect, switchTo, refresh}: Workspace & {
  connect: (setup: ProjectSetup) => void; switchTo: (branch: string) => Promise<void>;
}) {
  const [action, setAction] = useState<'Fork' | 'Merge' | 'Worktree' | 'Switch'>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [conflicts, setConflicts] = useState<string[]>([]);
  const [selected, setSelected] = useState('');
  const [existing, setExisting] = useState(false);
  const names = Object.keys(data.branches);
  const incoming = names.filter(name => name !== data.branch);
  const worktrees = names.filter(n => data.branches[n] === data.head);
  function show(next: typeof action, branch = '') {
    setAction(next); setError(''); setConflicts([]); setSelected(branch); setExisting(false);
  }
  return <>
    <div className="sp-actions branch-bar">
      <GitBranch size={16}/>
      <select aria-label="Knowledge branch" value={data.branch} disabled={locked} onChange={e => show('Switch', e.target.value)}>
        {names.map(name => <option key={name}>{name}</option>)}
      </select>
      <code title={data.head}>{short(data.head)}</code>
      <button className="sp-chip" onClick={() => show('Fork')}><GitFork size={14}/>Fork</button>
      {incoming.length > 0 && !locked &&
        <button className="sp-chip" onClick={() => show('Merge', incoming[0])}><GitMerge size={14}/>Merge</button>}
      {data.head !== 'empty' && worktrees.length > 0 &&
        <button className="sp-chip" onClick={() => show('Worktree', worktrees[0])}><FolderTree size={14}/>Worktree</button>}
    </div>
    {action && <Modal title={action === 'Worktree' ? 'Connect a worktree' : action + ' knowledge branch'}
      onClose={() => {if (!busy) show(undefined);}}>
      <form className="form-fields" onSubmit={async event => {
        event.preventDefault(); setBusy(true); setError('');
        const f = new FormData(event.currentTarget);
        try {
          if (action === 'Fork') {
            await post(base + '/fork', {pin: data.head, name: f.get('name')});
          } else if (action === 'Merge') {
            const result = await post<{conflicts?: string[]}>(base + '/merge', {expectedHead: data.head,
              source: selected, sourceHead: data.branches[selected], retryKey: crypto.randomUUID(),
              resolutions: Object.fromEntries(conflicts.map((name,i) => [name, f.get('resolve-' + i)]))});
            if (result.conflicts?.length) {setConflicts(result.conflicts); return;}
          } else if (action === 'Worktree') {
            connect(await post<ProjectSetup>(base + '/worktree', {pin: data.head, branch: selected, root: f.get('root'), existing}));
            return;
          } else {await switchTo(selected); return;}
          refresh();
        } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
      }}>
        {action === 'Fork' && <>
          <p>Start from {short(data.head)}. This creates a separate knowledge branch and leaves Codex on its current binding.</p>
          <label>Branch name<input name="name" data-autofocus required maxLength={100}/></label>
        </>}
        {action === 'Switch' && <p>Use <strong>{selected}</strong> for future Codex sessions in this checkout. Git files stay unchanged. Open a fresh thread after switching.</p>}
        {action === 'Merge' && <>
          <p>Combine knowledge into <strong>{data.branch}</strong>. Git files stay unchanged.</p>
          <label>Source branch<select value={selected} onChange={e => {setSelected(e.target.value); setConflicts([]);}}>
            {incoming.map(name => <option key={name}>{name}</option>)}</select></label>
          {conflicts.length > 0 && <p>Choose which entire specialist revision to keep for each conflict. Both original branches remain in history.</p>}
          {conflicts.map((name,i) => <label key={name}>{name}<select name={'resolve-' + i} required defaultValue="">
            <option value="">Choose a branch</option><option value="ours">{data.branch}</option><option value="theirs">{selected}</option>
          </select></label>)}
        </>}
        {action === 'Worktree' && <>
          <label>Knowledge branch<select value={selected} onChange={e => setSelected(e.target.value)}>
            {worktrees.map(name => <option key={name}>{name}</option>)}</select></label>
          <label className="checkbox-field"><input type="checkbox" checked={existing} onChange={e => setExisting(e.target.checked)}/>Register an existing worktree</label>
          <label>Absolute path<input name="root" required maxLength={4096}/></label>
          <p>{existing ? 'The existing checkout keeps its own Git revision. Check compatibility with this knowledge branch.' :
            'This creates a detached checkout at the saved Git revision. Uncommitted files cannot be restored.'} The new binding has its own token.</p>
        </>}
        {error && <p role="alert">{error}</p>}
        <button className="button primary" disabled={busy}>{action === 'Worktree' ? existing ? 'Register worktree' : 'Create worktree' :
          action === 'Merge' && conflicts.length > 0 ? 'Resolve and merge' : action + ' branch'}</button>
      </form>
    </Modal>}
  </>;
}
