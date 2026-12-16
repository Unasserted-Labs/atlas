import { useEffect, useState } from 'react';
import { ArrowUpRight, Copy, Plus, GitBranch, MessageCircle, Search } from 'lucide-react';
import { errorMessage, safeUrl } from './api';
import { Modal } from './Dialogs';
import { libraryApi } from './specialistApi';
import type { Inspection, Package, Snapshot, Specialist } from './specialistApi';

interface Props {
  heads: Specialist[]; selected: string;
  inspect: (id: string) => void; start: (snapshot?: Snapshot) => void; refresh: () => Promise<void>;
}

export default function SpecialistBrowser({heads, selected, inspect, start, refresh}: Props) {
  const [query, setQuery] = useState('');
  const [info, setInfo] = useState<Inspection>();
  const [task, setTask] = useState('');
  const [pack, setPack] = useState<Package>();
  const [copied, setCopied] = useState(false);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState('');
  const id = selected || heads[0]?.current;
  useEffect(() => {
    let alive = true;
    setPack(undefined); setCopied(false); setError(''); setInfo(undefined);
    if (id) libraryApi.inspect(id).then(detail => { if (alive) setInfo(detail); })
      .catch(e => { if (alive) setError(errorMessage(e)); });
    return () => {alive = false;};
  }, [id, heads.length, heads[0]?.current]);
  const snapshot = info?.snapshot;
  const revision = snapshot?.revision;
  const added = revision?.added;
  const current = heads.find(s => s.specialistId === revision?.specialistId);
  const tree: {item: Specialist; depth: number}[] = [];
  function visit(parent?: string, depth = 0) {
    for (const item of heads.filter(h => (h.catalog.parentId ?? undefined) === parent)) {
      tree.push({item, depth});
      visit(item.specialistId, depth + 1);
    }
  }
  visit();
  const matches = tree.filter(({item: h}) => (h.name + ' ' + h.description).toLowerCase().includes(query.toLowerCase()));
  return <div className="sp-browser">
    <aside className="sp-index">
      <label><Search size={16}/><input type="search" aria-label="Find a specialist" value={query} placeholder="Find a specialist"
        onChange={e => setQuery(e.target.value)}/></label>
      <button className="button secondary" onClick={() => setAdding(true)}><Plus size={16}/>Add knowledge</button>
      {matches.map(({item: s, depth}) => <button key={s.specialistId} style={{paddingLeft: 10 + Math.min(depth, 6) * 13}} className="sp-index-item" onClick={() => inspect(s.current)}
        aria-current={current?.specialistId === s.specialistId ? 'true' : undefined}>
        <span>{s.parent && <GitBranch size={14}/>} {s.name}{s.catalog.archived && ' · Archived'}</span><small>v{s.version}</small>
      </button>)}
      {!matches.length && heads.length > 0 && <p>No matches</p>}
    </aside>
    <div className="sp-scroll" key={id}><div className="sp-page">
      {error && <p role="alert">{error}</p>}
      {!heads.length && <><h1>Your specialist library</h1><p>Ask ATLAS to research a subject in Chat or add a first lesson here.</p>
        <button className="button primary" onClick={() => start()}>Start a chat</button></>}
      {info && snapshot && revision && added && <>
        <small>{current?.current === id ? 'CURRENT' : 'HISTORICAL'} · {new Date(revision.created).toLocaleString()}</small>
        <h1>{current?.name ?? revision.name}</h1>
        {current?.name !== revision.name && <small>Saved as {revision.name}</small>}
        {current && <details className="sp-edit">
          <summary>Organize specialist</summary>
          <form className="form-fields" key={JSON.stringify(current.catalog)} onSubmit={async event => {
            event.preventDefault();
            const data = new FormData(event.currentTarget);
            try {
              await libraryApi.organize(current.specialistId, {name: String(data.get('name')), archived: data.has('archived'),
                parentId: String(data.get('parentId')) || null, related: data.getAll('related').map(String)});
              await refresh();
              setInfo(await libraryApi.inspect(snapshot.id)); setError('');
            } catch (e) {setError(errorMessage(e));}
          }}>
            <label>Display name<input name="name" required defaultValue={current.name} maxLength={160}/></label>
            <label>Group under<select name="parentId" defaultValue={current.catalog.parentId || ''}>
              <option value="">Top level</option>{heads.filter(h => h !== current).map(h =>
                <option key={h.specialistId} value={h.specialistId}>{h.name}</option>)}
            </select></label>
            <label>Related specialists<select name="related" multiple defaultValue={current.catalog.related || []}>
              {heads.filter(h => h !== current).map(h => <option key={h.specialistId} value={h.specialistId}>{h.name}</option>)}
            </select></label>
            <label className="checkbox-field"><input type="checkbox" name="archived" defaultChecked={current.catalog.archived}/>Archive and exclude from discovery</label>
            <small>Grouping changes the current catalog. Pinned ancestry stays fixed.</small>
            <button className="button secondary">Save organization</button>
          </form>
        </details>}
        <div className="sp-actions">
          <select aria-label="Revision" value={snapshot.id} onChange={e => inspect(e.target.value)}>
            {info.history.map((item, i) => <option key={item} value={item}>v{info.history.length - i}{!i && ' · current'}</option>)}
          </select>
          <button className="button primary" onClick={() => start(snapshot)}><MessageCircle size={15}/>Chat with v{revision.version}</button>
          {current && current.current !== id && <button className="sp-chip" onClick={() => inspect(current.current)}>Latest · v{current.version}</button>}
        </div>
        <p className="sp-note">Snapshot <code>{snapshot.id}</code></p>
        <div className="sp-actions">
          {revision.parent && <button className="sp-chip" onClick={() => inspect(revision.parent!)}><GitBranch size={14}/>Pinned parent · {info.specialist.parentName} v{info.specialist.parentVersion}</button>}
          {revision.parents.slice(1).map(parent => <button className="sp-chip" key={parent} onClick={() => inspect(parent)}>Pinned parent · {parent.slice(0, 9)}</button>)}
          {info.related.map(item => <button className="sp-chip" key={item} onClick={() => inspect(item)}>Related · {heads.find(h => h.current === item)?.name || item.slice(0, 9)}</button>)}
        </div>
        <section>
          <h2>Added in v{revision.version}</h2>
          <small>{added.kind} · {added.provenance}</small>
          {!added.findings.some(f => f.text === added.text) && <p className="sp-original">{added.text}</p>}
          <p className="sp-note">{added.limitations}</p>
          {added.findings.map((f, i) => <div className="sp-claim" key={i}><p className={f.text === added.text ? 'sp-original' : undefined}>{f.text}</p>
            <small>{f.kind || 'Finding'} · {f.confidence} {f.sourceIndexes.map(n => <a key={n} href={'#source-' + n}>[{n + 1}] </a>)}</small></div>)}
          {revision.records.map(({item, artifactId}) => <div className="sp-record" key={artifactId}>
            <small>{item.kind} · {item.record?.evidenceStatus || added.kind} · {artifactId.slice(0, 10)}</small>
            {item.record?.code && <p>{item.record.code.repository} @ {item.record.code.revision} · {item.record.code.tests}</p>}
            {item.record?.supersedes && <p> {item.record.change === 'support' ? 'Adds evidence to' : item.record.change === 'refine' ? 'Refines' : 'Supersedes'} {item.record.supersedes.slice(0, 10)} · record version {item.record.version}</p>}
            {item.record?.contradicts && <p>Conflicts with {item.record.contradicts.slice(0, 10)}</p>}
            {current && !current.catalog.archived && <details>
              <summary>Correct this record</summary>
              <form className="sp-actions" onSubmit={async event => {
                event.preventDefault();
                const text = String(new FormData(event.currentTarget).get('correction'));
                try {
                  const response = await libraryApi.send({text, mode:'remember', pins:[snapshot.id], idempotencyKey:crypto.randomUUID(),
                    lessons:[{kind:'correction', text, supersedes:artifactId}]});
                  if (!response.result?.published) throw Error(response.result?.answer || 'Unable to publish correction.');
                  await refresh(); inspect(response.result.published.id);
                } catch (e) {setError(errorMessage(e));}
              }}>
                <input required name="correction" aria-label="Correction" maxLength={8000} placeholder="Corrected lesson and conditions"/>
                <button className="button secondary">Save correction</button>
              </form>
            </details>}
          </div>)}
          {added.sources.length > 0 && <h3>Sources</h3>}
          {added.sources.map((source, i) => <div key={i} id={'source-' + i}>
            [{i + 1}] {safeUrl(source.url) ? <a href={safeUrl(source.url)} target="_blank" rel="noreferrer">{source.title} <ArrowUpRight size={13}/></a> : source.title}
            <p className="sp-note">{source.excerpt}</p>
          </div>)}
          {revision.previous && <button className="sp-chip" onClick={() => inspect(revision.previous!)}>View previous revision · v{revision.version - 1}</button>}
        </section>
        <section>
          <h2>Knowledge through v{revision.version}</h2>
          <small>{revision.instructions}</small>
          {info.earlier.map(change => <button key={change.id} className="sp-earlier" onClick={() => inspect(change.id)}>
            <strong>v{change.version} · {change.kind}</strong><span>{change.excerpt}</span>
          </button>)}
          <p>Prepare a focused brief from this revision, earlier contributions and its pinned ancestors.</p>
          <form className="sp-actions" onSubmit={e => {
            e.preventDefault(); setCopied(false);
            libraryApi.context(task, [snapshot.id]).then(setPack).catch(e => setError(errorMessage(e)));
          }}>
            <input aria-label="Implementation task" required maxLength={4000} placeholder="Describe a task for your agent" value={task} onChange={e => {setTask(e.target.value);setPack(undefined);}}/>
            <button className="button secondary" disabled={!task.trim()}>Prepare context</button>
          </form>
          {pack && pack.snapshotIds[0] === snapshot.id && <div>
            <pre>{pack.evidence}</pre><p className="sp-note">{pack.estimatedTokens} estimated evidence tokens · {pack.limitations}</p>
            <button className="button secondary" onClick={() => navigator.clipboard.writeText(JSON.stringify(pack, null, 2))
              .then(() => setCopied(true)).catch(e => setError(errorMessage(e)))}><Copy size={15}/>{copied ? 'Copied' : 'Copy context'}</button>
          </div>}
        </section>
        <details><summary>Revision details</summary><pre>{JSON.stringify(snapshot, null, 2)}</pre></details>
      </>}
    </div></div>
    {adding && <AddKnowledge heads={heads} close={() => setAdding(false)} onSave={async saved => {
      await refresh();setAdding(false);inspect(saved.id);
    }}/>}
  </div>;
}

function AddKnowledge({heads, close, onSave}: {heads: Specialist[]; close: () => void; onSave: (item: Snapshot) => Promise<void>}) {
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const choices = heads.filter(h => !h.catalog.archived);
  return <Modal title="Add knowledge" onClose={close}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      setSaving(true);setError('');
      try {
        const result = await libraryApi.send({mode:'remember', text:String(data.get('text')), specialist:String(data.get('name')),
          provenance:String(data.get('source')) || undefined, parent:String(data.get('parent') ?? '') || undefined, idempotencyKey:crypto.randomUUID()});
        if (!result.result?.published) throw Error(result.result?.answer || 'Could not save this lesson.');
        await onSave(result.result.published);
      } catch (reason) {setError(errorMessage(reason));} finally {setSaving(false);}
    }}>
      <label>Specialist name<input name="name" list="choices" placeholder="Existing or new specialist" required maxLength={160}/></label>
      <datalist id="choices">{choices.map(h => <option key={h.specialistId} value={h.name}/>)}</datalist>
      <label>Lesson<textarea name="text" required rows={4} maxLength={8000} placeholder="What did you learn? Include any conditions or limitations."/></label>
      <label>Source or setup<input name="source" maxLength={500} placeholder="Optional"/></label>
      {choices.length > 0 && <label>Inherit for a new specialist<select name="parent">
        <option value="">No inherited knowledge</option>
        {choices.map(h => <option key={h.current} value={h.current}>{h.name} · v{h.version}</option>)}
      </select></label>}
      <small>This saves an attributed observation. Inheritance stays pinned to the selected revision.</small>
      {error && <p role="alert">{error}</p>}
      <button className="button primary" disabled={saving}>Save lesson</button>
    </form>
  </Modal>;
}
