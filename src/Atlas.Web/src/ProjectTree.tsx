import { useEffect, useState } from 'react';
import { FolderTree, GitBranch, Plus, RefreshCw, Tags } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { Modal } from './Dialogs';

interface Turn {
  id: string; sessionId: string; turnId: string; created: string;
  prompt: string | null; answer: string | null; status: string; conflict?: boolean;
  branch: string | null; revision: string | null; dirty: boolean | null;
  paths?: string[] | null; supersedes?: string | null; contradicts?: string | null;
  recall: {ids: string[]; omitted: number; tokens: number; reason: string; fetchedAt?: string | null} | null;
}

interface Specialist {
  id: string; version: string; name: string; kind: string; named: boolean; hidden: boolean;
  aliases: string[]; sessionCount: number; turnIds: string[];
}
interface Tree { specialists: Specialist[]; semantic: string }
const branches = [
  {kind: 'topic', label: 'Topics', Icon: Tags},
  {kind: 'path', label: 'Paths', Icon: FolderTree},
  {kind: 'custom', label: 'Custom', Icon: GitBranch}
];

const eligible = (turn: Turn) => turn.status === 'completed' && !turn.conflict;
const label = (turn: Turn) => turn.prompt?.slice(0, 96) || turn.id;
const turnUrl = (base: string, id: string) => base + '/turns/' + encodeURIComponent(id);

export default function ProjectTree({projectId}: {projectId: string}) {
  const base = '/projects/' + projectId;
  const [turns, setTurns] = useState<Turn[]>([]);
  const [tree, setTree] = useState<Tree>();
  const [selected, setSelected] = useState('');
  const [edit, setEdit] = useState<Specialist | 'new'>();
  const [link, setLink] = useState<Turn>();
  const [source, setSource] = useState<Turn>();
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [revision, setRevision] = useState(0);
  const [showHidden, setShowHidden] = useState(false);
  useEffect(() => {
    const controller = new AbortController();
    const options = {signal: controller.signal, cache: 'no-store' as const};
    setLoading(true); setError('');
    void Promise.all([request<{turns: Turn[]}>(base + '/timeline', options), request<Tree>(base + '/specialists', options)])
      .then(([page, catalog]) => {
        if (controller.signal.aborted) return;
        setTurns(page.turns); setTree(catalog);
      })
      .catch(e => {if (!controller.signal.aborted) setError(errorMessage(e));})
      .finally(() => {if (!controller.signal.aborted) setLoading(false);});
    return () => controller.abort();
  }, [base, revision]);

  const specialists = tree?.specialists || [];
  const visible = specialists.filter(s => !s.hidden || showHidden);
  const active = visible.find(s => s.id === selected);
  const ids = new Set(active?.turnIds);
  const localIds = new Set(turns.map(t => t.id));
  const incoming = new Map<string, Turn[]>();
  turns.forEach(t => {
    const id = t.supersedes || t.contradicts;
    if (id) incoming.set(id, [...(incoming.get(id) || []), t]);
  });
  const timeline = turns.filter(t => !active || ids.has(t.id));
  const older = active?.turnIds.filter(id => !localIds.has(id)) || [];
  const ready = turns.filter(eligible);
  async function openSource(id: string) {
    const details = document.getElementById('source-' + id);
    if (details instanceof HTMLDetailsElement) {
      details.open = true;
      details.querySelector('summary')?.focus();
      details.parentElement?.scrollIntoView({block: 'start'});
      return;
    }
    try {
      setError('');
      setSource(turns.find(t => t.id === id) ?? await request<Turn>(turnUrl(base, id), {cache: 'no-store'}));
    } catch (e) { setError(errorMessage(e)); }
  }

  return <>
    <section aria-label="Knowledge tree">
      <div className="sp-actions project-head">
        <h2>Knowledge tree</h2>
        <button className="sp-chip" disabled={loading} onClick={() => setRevision(value => value + 1)}>
          <RefreshCw size={13}/>Refresh</button>
        {turns.length > 0 && <button className="sp-chip" disabled={loading} onClick={() => setEdit('new')}>
          <Plus size={13}/>New specialist</button>}
      </div>
      {loading && <small role="status">Loading project…</small>}
      {error && <p role="alert">{error}</p>}
      {tree && <>
        <small>{tree.semantic}</small>
        {!visible.length && <p className="sp-note">Recurring topics and file paths across sessions appear here automatically. Each turn can belong to several specialists.</p>}
        <div className="project-branches">
          {branches.map(({kind, label, Icon}) => {
            const items = visible.filter(s => s.kind === kind);
            return items.length > 0 && <div key={kind} className="project-branch">
              <span><Icon size={15}/>{label}</span>
              <div className="sp-actions">{items.map(s =>
                <button key={s.id} className="sp-chip" aria-pressed={active === s}
                  onClick={() => setSelected(active === s ? '' : s.id)}>
                  {s.name} {s.hidden && ' · Hidden'}<span>{s.turnIds.length}</span>
                </button>)}</div>
            </div>;
          })}
        </div>
        {specialists.some(s => s.hidden) && <button className="sp-chip" onClick={() => setShowHidden(value => !value)}>
          {showHidden ? 'Show active only' : 'Show hidden specialists'}</button>}
      </>}
    </section>
    {tree && <section aria-label="Timeline">
      <div className="sp-actions project-head">
        <h2>{active?.name || 'Timeline'}</h2>
        {active && <>
          <button className="sp-chip" disabled={loading} onClick={() => setEdit(active)}>Edit specialist</button>
          <button className="sp-chip" onClick={() => setSelected('')}>Full timeline</button>
        </>}
      </div>
      {active ? <>
        <small>{active.named ? 'Named' : 'Automatic'} · {active.sessionCount} {active.sessionCount === 1 ? 'session' : 'sessions'} · {active.turnIds.length} {active.turnIds.length === 1 ? 'turn' : 'turns'}
          {active.aliases.length > 0 && ' · Also known as ' + active.aliases.join(', ')}</small>
        {active.hidden && <p className="sp-note">Hidden from specialist matching. The original turns stay on the timeline.</p>}
      </> : !turns.length ? <p>No turns captured yet. After connecting Codex, send a message in this checkout and refresh.</p> :
        <small>Showing up to 100 turns · Newest first</small>}
      {timeline.map(t => <article key={t.id} className="sp-claim">
        <small>{new Date(t.created).toLocaleString()} · {t.status}{t.conflict && ' · Conflicting event'} · {t.branch || 'Unknown branch'}
          {t.revision && ' · ' + t.revision.slice(0, 10)}{t.dirty != null && (t.dirty ? ' · Modified' : ' · Clean')}</small>
        <p className="sp-original">{t.prompt && t.prompt.length > 480 ? t.prompt.slice(0, 480) + '…' : t.prompt || 'No prompt captured'}</p>
        {(t.supersedes || t.contradicts) && <button className="sp-chip" onClick={() => void openSource((t.supersedes || t.contradicts)!)}>
          {t.supersedes ? 'Replaces earlier turn' : 'Conflicts with earlier turn'}</button>}
        {incoming.get(t.id)?.map(later => <button key={later.id} className="sp-chip" onClick={() => void openSource(later.id)}>
          {later.supersedes ? 'Replaced by later turn' : 'Conflicts with later turn'}</button>)}
        <details className="sp-diagnostics" id={'source-' + t.id}>
          <summary>{t.answer ? 'Answer' : 'No answer captured'} · {t.recall ? t.recall.ids.length + ' selected for recall' : 'Turn details'}</summary>
          {t.prompt && t.prompt.length > 480 && <p className="sp-original">{t.prompt}</p>}
          {t.answer && <p className="sp-original">{t.answer}</p>}
          {!!t.paths?.length && <p>Changed files</p>}
          {t.paths?.map(path => <code key={path}>{path}</code>)}
          {t.recall && <>
            {t.recall.ids.length > 0 && <p>{t.recall.fetchedAt ? 'Fetched at ' + new Date(t.recall.fetchedAt).toLocaleString() : 'No fetch recorded'}</p>}
            <p>{t.recall.reason} · {t.recall.tokens} estimated tokens · {t.recall.omitted} omitted</p>
            {t.recall.ids.length > 0 && <><p>Selected sources</p>
              {t.recall.ids.map(id => <button className="sp-chip" key={id} title={id} onClick={() => void openSource(id)}>
                View source · {turns.find(row => row.id === id)?.prompt?.slice(0, 64) || id.slice(0, 10)}
              </button>)}</>}
          </>}
          <p>Session {t.sessionId} · Turn {t.turnId} · Source {t.id}</p>
          {eligible(t) && <button className="sp-chip" disabled={loading} onClick={() => setLink(t)}>Link earlier turn</button>}
        </details>
      </article>)}
      {older.length > 0 && <details className="sp-edit">
        <summary>Earlier sources ({older.length})</summary>
        {older.map(id => <button key={id} className="sp-chip" onClick={() => void openSource(id)}>View source · {id}</button>)}
      </details>}
    </section>}
    {source && <Modal title="Source turn" onClose={() => setSource(undefined)}>
      <div className="form-fields">
        <small>{new Date(source.created).toLocaleString()} · {source.id}</small>
        <strong className="sp-original">{source.prompt}</strong><p className="sp-original">{source.answer}</p>
        {source.paths?.map(path => <code key={path}>{path}</code>)}
        {eligible(source) && <button className="sp-chip" onClick={() => {setLink(source); setSource(undefined);}}>Link earlier turn</button>}
      </div>
    </Modal>}
    {edit && <SpecialistEditor initial={edit === 'new' ? undefined : edit} turns={ready} groups={specialists}
      close={() => setEdit(undefined)} save={async update => {
        const catalog = await post<Tree>(base + '/specialists', update);
        setTree(catalog); setEdit(undefined);
        setSelected(update.hidden ? '' : update.id ?? catalog.specialists.find(s => !specialists.some(old => s.id === old.id))?.id ?? '');
      }}/>}
    {link && <RelationEditor turn={link} choices={ready.filter(t => t.created < link.created)}
      close={() => setLink(undefined)} save={async relation => {
        await post<Turn>(turnUrl(base, link.id) + '/relation', relation);
        setLink(undefined); setRevision(value => value + 1);
      }}/>}
  </>;
}

type Edit = Pick<Specialist, 'name' | 'turnIds' | 'aliases' | 'hidden'> & {id?: string; version?: string};
function SpecialistEditor({initial, turns, groups, close, save}: {
  initial?: Specialist; turns: Turn[]; groups: Specialist[]; close: () => void; save: (update: Edit) => Promise<void>;
}) {
  const [members, setMembers] = useState(new Set(initial?.turnIds));
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [extra, setExtra] = useState(new Set(initial?.turnIds));
  const candidates = groups.filter(s => s.id !== initial?.id);
  const localIds = new Set(turns.map(t => t.id));
  const older = [...extra].filter(id => !localIds.has(id));
  function toggle(id: string, checked: boolean) {
    const next = new Set(members);
    if (checked) next.add(id); else next.delete(id);
    setMembers(next);
  }
  return <Modal title={initial ? 'Edit specialist' : 'New specialist'} onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      const aliases = String(data.get('aliases')).split('\n').map(a => a.trim()).filter(Boolean);
      const turnIds = [...new Set([...members, ...String(data.get('older')).split(/\s+/).filter(Boolean)])];
      if (aliases.length > 12 || aliases.some(a => a.length > 80)) return setError('Use up to 12 aliases with at most 80 characters each.');
      if (!turnIds.length || turnIds.length > 4096) return setError('Choose between 1 and 4,096 source turns.');
      setBusy(true); setError('');
      try {
        await save({id: initial?.id, version: initial?.version, name: String(data.get('name')).trim(), aliases, turnIds, hidden: data.has('hidden')});
      } catch (e) {setError(errorMessage(e)); setBusy(false);}
    }}>
      <label>Specialist name<input data-autofocus name="name" required maxLength={80} defaultValue={initial?.name}/></label>
      <label>Aliases (one per line)<textarea name="aliases" rows={2} defaultValue={initial?.aliases.join('\n')}/></label>
      <small>Add up to 12 alternate names to match future prompts in this project.</small>
      {candidates.length > 0 && <label>Include turns from another specialist
        <select value="" onChange={e => {
          const item = candidates.find(s => s.id === e.target.value);
          if (item) {
            setMembers(new Set([...members, ...item.turnIds]));
            setExtra(new Set([...extra, ...item.turnIds]));
          }
        }}>
          <option value="">Choose a specialist</option>
          {candidates.map(s => <option key={s.id} value={s.id}>{s.name} ({s.turnIds.length})</option>)}
        </select>
      </label>}
      <fieldset><legend>Source turns ({members.size} selected)</legend>
        {turns.map(t => <label key={t.id} className="checkbox-field" title={t.id}>
          <input type="checkbox" checked={members.has(t.id)} onChange={e => toggle(t.id, e.target.checked)}/>{label(t)}</label>)}
        {older.map(id => <label key={id} className="checkbox-field">
          <input type="checkbox" checked={members.has(id)} onChange={e => toggle(id, e.target.checked)}/>{id}</label>)}
      </fieldset>
      <label>Add older source IDs<input name="older" placeholder="Separate IDs with spaces"/></label>
      <label className="checkbox-field"><input type="checkbox" name="hidden" defaultChecked={initial?.hidden}/>
        Hide from specialist matching and keep the history</label>
      {error && <div role="alert">{error}</div>}
      <button className="button primary" disabled={busy}>Save specialist</button>
    </form>
  </Modal>;
}

function RelationEditor({turn, choices, close, save}: {
  turn: Turn; choices: Turn[]; close: () => void;
  save: (relation: {supersedes: string | null; contradicts: string | null}) => Promise<void>;
}) {
  const current = turn.supersedes || turn.contradicts;
  const [kind, setKind] = useState(turn.contradicts ? 'contradicts' : 'supersedes');
  const [target, setTarget] = useState(current || '');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  return <Modal title="Link earlier turn" onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault(); setBusy(true); setError('');
      try {
        await save({supersedes: kind === 'supersedes' ? target.trim() : null, contradicts: kind === 'contradicts' ? target.trim() : null});
      } catch (e) {setError(errorMessage(e)); setBusy(false);}
    }}>
      <p>{label(turn)}</p>
      <label>Relationship<select value={kind} onChange={e => setKind(e.target.value)}>
        <option value="supersedes">Replaces an earlier turn</option>
        <option value="contradicts">Conflicts with an earlier turn</option>
        {current && <option value="clear">Remove link</option>}
      </select></label>
      {kind !== 'clear' && <>
        <label>Earlier turn<select value={choices.some(t => t.id === target) ? target : ''} onChange={e => setTarget(e.target.value)}>
          <option value="">Choose a turn or paste an ID below</option>
          {choices.map(t => <option value={t.id} key={t.id}>{label(t)}</option>)}
        </select></label>
        <label>Source ID<input required value={target} onChange={e => setTarget(e.target.value)}/></label>
      </>}
      {error && <div role="alert">{error}</div>}
      <button className="button primary" disabled={busy}>Save link</button>
    </form>
  </Modal>;
}
