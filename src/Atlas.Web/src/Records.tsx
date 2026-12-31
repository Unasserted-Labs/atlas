import { useEffect, useRef, useState, type ComponentProps } from 'react';
import { ArrowLeft, FolderTree, Network, MessagesSquare, FileText, GitCompare, History, ListChecks, LockKeyhole, Pencil, Plus, RefreshCw, Search, TriangleAlert, X } from 'lucide-react';
import { Modal } from './Dialogs';
import { CompareRecord, FolderHistory, short, time, type Revision } from './FolderHistory';
import { Proposal, transitions, type Action, type VersionedLesson } from './Proposal';
import { useQuery } from './api';
import { Graph } from './Graph';
import { FolderConsult } from './Consult';
import { Specialists, type Catalog } from './Specialists';
import type { Desktop } from './Desktop';
import type { Folder } from './Folders';

type View = 'working' | 'graph' | 'history' | 'specialists' | 'consult' | Revision;
type Finding = {id: string; code: string; detail: string};
type Page = {total: number; records: VersionedLesson[]; findings: Finding[]};
const pageSize = 50;

export function Records({folder, desktop}: {folder: Folder; desktop?: Desktop}) {
  const base = '/folders/' + folder.id;
  const [view, navigate] = useState<View>('working');
  const [revision, refresh] = useState(0);
  const [notice, setNotice] = useState('');
  function visit(next: View) {navigate(next); setNotice('');}
  function reload(message = '') {refresh(n => n + 1); setNotice(message);}
  return <>
    <div className="folder-toolbar">
      <nav aria-label="Folder views">
        <button aria-current={view === 'working' ? 'page' : undefined} onClick={() => visit('working')}>
          <FileText size={16}/>Records
        </button>
        <button aria-current={view === 'graph' ? 'page' : undefined} onClick={() => visit('graph')}>
          <Network size={16}/>Graph
        </button>
        <button aria-current={view === 'history' || typeof view === 'object' ? 'page' : undefined} onClick={() => visit('history')}>
          <History size={16}/>Timeline
        </button>
        <button aria-current={view === 'specialists' ? 'page' : undefined} onClick={() => visit('specialists')}>
          <FolderTree size={16}/>Specialists
        </button>
        <button aria-current={view === 'consult' ? 'page' : undefined} onClick={() => visit('consult')}>
          <MessagesSquare size={16}/>Consult
        </button>
      </nav>
      {typeof view === 'object' ? <>
        <small className="folder-at"><LockKeyhole size={14}/>Read only · <code title={view.revision}>{short(view.revision)}</code>
          <span title={view.summary}>{view.summary}</span></small>
        <button className="button secondary" onClick={() => visit('working')}><ArrowLeft size={15}/>Back to working files</button>
      </> : <small>Working files · Commit changes with Git</small>}
      <button className="button secondary" onClick={() => reload()} title="Reload files and Git history">
        <RefreshCw size={15}/>Refresh
      </button>
    </div>
    {notice && <div className="folder-notice" role="status">{notice} Review and commit the changes with Git.
      <button aria-label="Dismiss" onClick={() => setNotice('')}><X size={15}/></button>
    </div>}
    {view === 'specialists' ? <Specialists {...{base, desktop, reload}} refresh={revision}/> :
      view === 'consult' ? <FolderConsult key={revision} base={base} refresh={revision}/> :
      view === 'history' ? <main className="timeline-scroll"><FolderHistory base={base} refresh={revision} inspect={visit}/></main> :
      <RecordBrowser key={typeof view === 'object' ? view.revision : 'working'} base={base} refresh={revision} reload={reload}
        at={typeof view === 'object' ? view.revision : undefined} graph={view === 'graph'} browse={() => visit('working')}/>}
  </>;
}

type Filter = {search?: string; status?: string; id?: string; offset?: number};

function RecordBrowser({base, at, refresh, reload, graph, browse}: {
  base: string; at?: string; refresh: number; reload: (message: string) => void; graph: boolean; browse: () => void;
}) {
  const [filters, setFilters] = useState<Filter>({});
  const [id, select] = useState('');
  const [action, edit] = useState<Action>();
  const [showWarnings, warn] = useState(false);
  const search = useRef<HTMLInputElement>(null);
  const {data, error} = useQuery<Page>(base + '/open', {...filters, at}, refresh);
  const current = data?.records.find(r => r.lesson.id === id) ?? data?.records[0];
  const {offset = 0, status, search: term} = filters;
  const filtered = !!(status || term || filters.id);
  const findings = data?.findings ?? [];
  const flagged = new Set(findings.map(f => f.id));

  useEffect(() => {
    function keydown(e: KeyboardEvent) {
      if (search.current && (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k' && !document.querySelector('dialog[open]')) {
        e.preventDefault(); search.current.select();
      }
    }
    window.addEventListener('keydown', keydown);
    return () => window.removeEventListener('keydown', keydown);
  }, []);

  function filter(next: Filter, chosen = '') {
    setFilters(next); select(chosen);
    if (search.current) search.current.value = next.search ?? next.id ?? '';
  }
  function reveal(chosen: string) {
    // For filtered or paginated stores the desired record may be off-page.
    filter(!filtered && data && data.total < pageSize ? {} : {id: chosen}, chosen);
  }

  // Keep the same page and filters when switching between the graph and the reader.
  if (graph) {
    if (error) return <p className="sp-page" role="alert">{error}</p>;
    if (!data) return <p className="sp-page" role="status">Reading records…</p>;
    return <Graph {...{base, refresh, filtered}} records={data.records} selected={current?.lesson.id}
      page={offset / pageSize + 1} pages={Math.ceil(data.total / pageSize)} open={chosen => {select(chosen); browse();}}/>;
  }

  return <main className="record-browser">
    <aside className="record-index">
      <div className="record-tools">
        <form className="lookup" onSubmit={e => {
          e.preventDefault(); filter({search: search.current?.value.trim(), status});
        }}>
          <button aria-label="Search"><Search size={16}/></button>
          <input ref={search} type="search" defaultValue={term ?? filters.id} aria-label="Search records" placeholder="Search records" maxLength={256}
            onChange={e => {if (!e.target.value && (term || filters.id)) filter({status});}}/>
          <kbd>Ctrl K</kbd>
        </form>
        <div className="sp-actions">
          <select aria-label="Filter by status" value={status ?? ''} onChange={e => filter({status: e.target.value || undefined, search: term})}>
            <option value="">All statuses</option>
            {Object.keys(transitions).map(s => <option key={s}>{s}</option>)}
          </select>
          {!at && <button className="button primary" disabled={!data} onClick={() => edit({mode: 'create'})}>
            <Plus size={15}/>New proposal
          </button>}
        </div>
        {!!findings.length && <button className="record-warnings" onClick={() => warn(true)}>
          <TriangleAlert size={16}/>{findings.length} {findings.length === 1 ? 'warning' : 'warnings'} in this folder
        </button>}
        <div className="record-count">
          <small>{data && <>{data.total} {data.total === 1 ? 'record' : 'records'}</>}</small>
          {(filtered || !!offset) && <button onClick={() => filter({})}>Show all</button>}
        </div>
      </div>
      <nav aria-label="Records" key={JSON.stringify(filters)}>
        {data?.records.map(({lesson}) =>
          <button key={lesson.id} aria-current={current?.lesson.id === lesson.id || undefined}
            onClick={() => select(lesson.id)} title={lesson.id}>
            <small><span className="record-status" data-status={lesson.status}>{lesson.status}</span> · {lesson.kind}
              {flagged.has(lesson.id) && <TriangleAlert aria-label="Warning" size={15}/>}</small>
            <strong>{lesson.title}</strong><small>{lesson.scope}</small>
          </button>)}
      </nav>
      {data && (offset > 0 || data.total > pageSize) && <div className="record-pages">
        <button disabled={!offset} onClick={() => filter({...filters, offset: offset - pageSize})}>Previous</button>
        <small>Page {offset / pageSize + 1}</small>
        <button disabled={offset + pageSize >= data.total} onClick={() => filter({...filters, offset: offset + pageSize})}>Next</button>
      </div>}
    </aside>
    <div className="record-scroll" key={current?.lesson.id}>
      {error ? <div className="empty-knowledge"><p role="alert">{error}</p><p>Check the folder and refresh to try again.</p></div> :
        !data ? <p className="sp-page" role="status">Reading records…</p> :
        !current ? <div className="empty-knowledge">
          <FileText size={32}/>
          <h2>{filtered || offset ? 'No matching records' : at ? 'No records at this commit' : 'No records yet'}</h2>
          {filtered || offset ? <p>Choose Show all to clear the filters.</p> : !at && <p>Use New proposal to capture a lesson.
            Include the reason, the evidence and when to reconsider it.</p>}
        </div> :
        <Reader {...{base, at, refresh, edit, current, reveal}} findings={findings.filter(f => f.id === current.lesson.id)}/>}
    </div>
    {action && <FolderProposal {...{base, action}} close={() => edit(undefined)}
      warnings={findings.filter(f => f.id === current?.lesson.id).map(f => f.detail)}
      saved={(chosen, message) => {edit(undefined); reveal(chosen); reload(message);}}/>}
    {showWarnings && <Modal title="Folder warnings" onClose={() => warn(false)}>
      <p>Check these findings across all records before relying on a lesson.</p>
      <div className="warning-list">
        {findings.map((f, i) => f.id.includes('#') ? <div className="record-warning" key={i}>
          <span><strong>{f.id} · {f.code}</strong><br/>{f.detail} Review this read-only dependency under Specialists.</span>
        </div> : <button key={i} onClick={() => {warn(false); reveal(f.id);}}>
          <strong>{f.id} · {f.code}</strong><span>{f.detail}</span>
        </button>)}
      </div>
    </Modal>}
  </main>;
}

function FolderProposal(props: Omit<ComponentProps<typeof Proposal>, 'specialists'>) {
  const {data, error} = useQuery<Catalog>(props.base + '/catalog', {});
  if (!data) return <Modal title="Proposal" onClose={props.close}>
    {error ? <p role="alert">{error}</p> : <p role="status">Reading specialists…</p>}
  </Modal>;
  return <Proposal {...props} specialists={data.specialists}/>;
}

function Reader({base, at, refresh, current, findings, edit, reveal}: {
  reveal: (id: string) => void;
  base: string; at?: string; refresh: number; current: VersionedLesson; findings: Finding[]; edit: (next: Action) => void;
}) {
  const [comparing, compare] = useState(false);
  const {lesson: r, version} = current;
  return <article className="record-paper paper reader">
    <div className="sp-actions">
      <span className="record-status" data-status={r.status}>{r.status}</span><small>{r.kind}</small>
      {at ? <button className="button secondary" onClick={() => compare(!comparing)}>
        <GitCompare size={15}/>{comparing ? 'Back to record' : 'Compare to current'}
      </button> : <>
        {r.status === 'proposed' && <button className="button secondary" onClick={() => edit({mode: 'edit', record: current})}>
          <Pencil size={15}/>Edit proposal
        </button>}
        {!!transitions[r.status].length && <button className="button secondary" onClick={() => edit({mode: 'review', record: current})}>
          <ListChecks size={16}/>Review
        </button>}
      </>}
    </div>
    <h1>{r.title}</h1>
    <div className="byline">{r.scope}</div>
    {findings.map((f, i) => <div className="record-warning" key={i}>
      <TriangleAlert size={17}/><span><b>{f.code}</b> · {f.detail}</span>
    </div>)}
    {at && comparing ? <CompareRecord {...{base, at, refresh}} before={r}/> : <>
      {r.key && <div className="record-choice"><strong>{r.key}</strong><span>{r.choice}</span></div>}
      <p>{r.body}</p>
      {r.appliesWhen && <><h3>Applies when</h3><p>{r.appliesWhen}</p></>}
      {r.when && <><h3>Required facts</h3><pre>{JSON.stringify(r.when, null, 2)}</pre></>}
      {r.limitations && <><h3>Limitations</h3><p>{r.limitations}</p></>}
      <h3>Evidence</h3>
      <p>{r.evidence}</p>
      {r.check && <><h3>How to verify</h3><pre>{r.check}</pre></>}
      <dl>
        {!!r.specialists?.length && <><dt>Specialists</dt><dd>{r.specialists.join(', ')}</dd></>}
        {r.supersedes && <><dt>Supersedes</dt><dd><button className="sp-chip"
          onClick={() => reveal(r.supersedes!)}>{r.supersedes}</button></dd></>}
        <dt>Origin</dt><dd>{r.origin}</dd>
        {r.author && <><dt>Author</dt><dd>{r.author}</dd></>}
        {r.created && <><dt>Created</dt><dd>{time(r.created)}</dd></>}
        {r.sourceOrigin && <><dt>Source origin</dt><dd>{r.sourceOrigin}</dd></>}
        {!!r.sources?.length && <><dt>Sources</dt><dd>{r.sources.map(s => <div key={s}><code>{s}</code></div>)}</dd></>}
        {r.dirty != null && <><dt>Working tree at capture</dt><dd>{r.dirty ? 'Uncommitted changes' : 'Clean'}</dd></>}
        {r.path && <><dt>Source</dt><dd><code>{r.path}</code></dd></>}
        {r.revision && <><dt>Source revision</dt><dd><code>{r.revision}</code></dd></>}
        {r.eventId && <><dt>Event ID</dt><dd><code>{r.eventId}</code></dd></>}
        <dt>File</dt><dd><code>.atlas/records/{r.id}.md</code></dd>
        <dt>Version</dt><dd><code>{version}</code></dd>
      </dl>
    </>}
  </article>;
}
