import { useRef, useState } from 'react';
import { Folder } from 'lucide-react';
import { Modal } from './Dialogs';
import { errorMessage, post } from './api';
import { accepted, byline, kinds, requiredFacts, short, useQuery, type Entry, type Records, type Specialist } from './projectApi';

export function Directory({topics, selected, select}: {
  topics: Specialist[]; selected: string; select: (name: string) => void;
}) {
  const groups = new Map<string, Specialist[]>();
  for (const topic of topics) {
    const parent = topic.parent ?? '';
    if (!groups.has(parent)) groups.set(parent, []);
    groups.get(parent)!.push(topic);
  }
  const children = (name = ''): React.ReactNode => groups.get(name)?.map(t =>
    <li key={t.id}>
      <button aria-pressed={selected === t.name} onClick={() => select(t.name)} title={t.description}>
        <Folder size={15}/><span>{t.name}</span><small>{t.count}</small>
      </button>
      {groups.has(t.name) && <ul>{children(t.name)}</ul>}
    </li>);
  return <aside className="project-directory" aria-label="Specialist directory">
    <h2 className="kicker">Specialists</h2>
    <button aria-pressed={!selected} onClick={() => select('')}><span>All lessons</span></button>
    <ul>{children()}</ul>
  </aside>;
}

export function Evidence({base, head, id, specialist, close, correct}: {
  base: string; head: string; id: string; specialist: string; close: () => void; correct?: (entry: Entry) => void;
}) {
  const [selected, setSelected] = useState(id);
  const {data, error} = useQuery<Records>(base + '/read', {pin: head, id: selected, specialist: selected === id ? specialist : undefined});
  const record = data?.records.find(r => r.id === selected);
  return <Modal title="Lesson evidence" onClose={close}>
    <div className="form-fields">
      {record ? <>
        <div><strong>{record.specialist} · {record.kind}</strong>
          <p>{byline(record)}</p>
          <small>Lesson <code>{record.id}</code></small>
          <p>{record.revision && 'Source ' + short(record.revision)}
            {record.revision && (record.dirty === true ? ' · Uncommitted changes' : record.dirty == null ? ' · Working tree state unknown' : ' · Clean')}</p></div>
        <p className="sp-original">{record.text}</p>
        {record.sourceChanged && <p role="alert">The project revision changed since this lesson. Recheck the result before relying on it.</p>}
        {!!record.missingSources?.length && <p role="alert">Missing evidence in this folder · {record.missingSources.join(", ")}</p>}
        {record.decision && <p>Decision · {record.decision} → {record.outcome}</p>}
        {record.when && <div><strong>Required facts</strong><pre>{JSON.stringify(record.when, null, 2)}</pre></div>}
        {record.origin && <p>Origin · {record.origin}</p>}
        {record.appliesWhen && <div><strong>Applies when</strong><p>{record.appliesWhen}</p></div>}
        {record.basis && <div><strong>Evidence</strong><p>{record.basis}</p></div>}
        {record.check && <div><strong>How to verify</strong><pre>{record.check}</pre></div>}
        {record.limitations && <div><strong>Limitations</strong><p>{record.limitations}</p></div>}
        {record.sources.length > 0 && <div><strong>Sources</strong>{record.sources.map(s => <p key={s}>{s}</p>)}</div>}
        <div className="sp-actions">
          {record.supersedes && <button className="sp-chip" onClick={() => setSelected(record.supersedes!)}>Previous lesson</button>}
          {id !== selected && <button className="sp-chip" onClick={() => setSelected(id)}>Return to selection</button>}
          {correct && accepted(record) && <button className="button secondary" onClick={() => correct(record)}>Correct lesson</button>}
        </div>
      </> : error || data ? <p role="alert">{error || 'Lesson unavailable.'}</p> : <p role="status">Reading evidence…</p>}
    </div>
  </Modal>;
}

interface DialogProps { base: string; head: string; close: () => void; refresh: () => void }
export function RecordEditor({base, head, topics, selected, initial, close, refresh}: DialogProps & {
  topics: Specialist[]; selected: string; initial?: Entry;
}) {
  const [text, setText] = useState('');
  const [kind, setKind] = useState(initial ? 'correction' : 'decision');
  const [sources, setSources] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const retry = useRef({payload: '', key: ''});
  const lines = (source: string) => source.split('\n').map(s => s.trim()).filter(Boolean);
  return <Modal title={initial ? 'Correct lesson' : 'Add lesson'} onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault(); setBusy(true); setError('');
      const f = new FormData(event.currentTarget);
      let when;
      try { when = requiredFacts(String(f.get('when'))); }
      catch (e) {setError(errorMessage(e)); setBusy(false); return;}
      const change = {
        when, decision: f.get('decision') || undefined, outcome: f.get('outcome') || undefined, origin: f.get('origin') || undefined,
        specialist: f.get('specialist'), kind, text, supersedes: initial?.id, sources: lines(sources),
        appliesWhen: f.get('appliesWhen'), check: f.get('check'), basis: f.get('basis'), limitations: f.get('limitations'), parent: f.get('parent') || undefined,
        description: f.get('description') || undefined, renameTo: f.get('renameTo') || undefined,
        aliases: f.get('aliases') ? lines(String(f.get('aliases'))) : undefined,
        paths: f.get('paths') ? lines(String(f.get('paths'))) : undefined
      };
      const payload = {expectedHead: head, changes: [change]};
      const json = JSON.stringify(payload);
      if (retry.current.payload !== json) retry.current = {payload: json, key: crypto.randomUUID()};
      try {
        await post(base + '/save', {...payload, retryKey: retry.current.key});
        refresh();
      } catch (e) {setError(errorMessage(e)); setBusy(false);}
    }}>
      <label>Specialist<input data-autofocus name="specialist" list="project-topics" maxLength={100} placeholder="Choose or name a specialist"
        required defaultValue={initial?.specialist ?? selected} readOnly={!!initial}/></label>
      <datalist id="project-topics">{topics.map(t => <option key={t.id}>{t.name}</option>)}</datalist>
      {initial ? <p>Replaces “{initial.text.slice(0,160)}”</p> :
        <label>Lesson type<select aria-label="Lesson type" value={kind} onChange={e => setKind(e.target.value)}>
          {kinds.filter(k => k !== 'correction').map(k => <option key={k}>{k}</option>)}
        </select></label>}
      <label>Lesson<textarea value={text} onChange={e => setText(e.target.value)} rows={4} maxLength={32000} required/></label>
      <label>Applies when<input name="appliesWhen" maxLength={1000} placeholder="Conditions and assumptions"/></label>
      <label>Evidence<input name="basis" maxLength={1000} placeholder="Observed result or rationale"/></label>
      <label>How to verify<textarea name="check" maxLength={1000} rows={2} placeholder="Reproduction steps or test command"/></label>
      <label>Sources, one per line<textarea value={sources} onChange={e => setSources(e.target.value)} rows={2}/></label>
      <label>Limitations<input name="limitations" maxLength={1000}/></label>
      <details open={!!(initial?.when || initial?.decision || initial?.origin)}>
        <summary>Conditions and decisions</summary>
        <div className="form-fields">
          <small>Use a shared decision key and distinct outcomes for incompatible choices. All required facts must match.</small>
          <label>Decision key<input name="decision" maxLength={100} defaultValue={initial?.decision} placeholder="frame.tray-surface"/></label>
          <label>Outcome<input name="outcome" maxLength={100} defaultValue={initial?.outcome} placeholder="native-flyout"/></label>
          <label>Required facts (JSON)<textarea name="when" rows={3} defaultValue={initial?.when && JSON.stringify(initial.when)}
            placeholder={'{"platform":["windows","macos"],"content":["commands"]}'}/></label>
          <label>Evidence origin<input name="origin" maxLength={256} defaultValue={initial?.origin} placeholder="Issue or source revision"/></label>
        </div>
      </details>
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
      {error && <p role="alert">{error}</p>}
      <small>This saves an accepted lesson. Use New proposal under Records if it still needs review.</small>
      <button className="button primary" disabled={busy}>Accept and save lesson</button>
    </form>
  </Modal>;
}

export function LinkLesson({base, head, entry, topics, close, refresh}: DialogProps & {entry: Entry; topics: Specialist[]}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const retry = useRef({name: '', key: ''});
  return <Modal title="Link to specialist" onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault(); setBusy(true); setError('');
      const name = String(new FormData(event.currentTarget).get('name')).trim();
      if (name !== retry.current.name) retry.current = {name, key: crypto.randomUUID()};
      try {
        await post(base + '/save', {expectedHead: head, retryKey: retry.current.key,
          changes: [{specialist: name, kind: 'link', linkId: entry.id, text: ''}]});
        refresh();
      } catch (e) {setError(errorMessage(e)); setBusy(false);}
    }}>
      <p>{entry.text}</p>
      <small>Both specialists will use the same lesson, including future corrections.</small>
      <label>Target specialist<input data-autofocus name="name" required maxLength={100} list="other-topics"
        placeholder="Choose or name a specialist"/></label>
      <datalist id="other-topics">{topics.filter(t => t.name !== entry.specialist).map(t => <option key={t.id}>{t.name}</option>)}</datalist>
      {error && <p role="alert">{error}</p>}
      <button className="button primary" disabled={busy}>Save link</button>
    </form>
  </Modal>;
}
