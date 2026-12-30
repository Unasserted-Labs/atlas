import { useMemo, useState } from 'react';
import { ArrowRight, ArrowRightLeft, ChevronDown, ChevronUp } from 'lucide-react';
import { Comparison } from './Knowledge';
import { short, time, useQuery, type Commit, type History } from './projectApi';
import { clip, useSnapshot, type Snapshot } from './snapshot';

export type Pair = {from: string; to: string};
type Props = {base: string; head: string; commits: Commit[]};
const day = (c: Commit) => new Date(c.created).toLocaleDateString(undefined,{weekday:'long',month:'short',day:'numeric',year:'numeric'});
const range = (c: Commit) => ({from:c.parents[0] || 'empty', to:c.id});

export function Timeline({base, head, commits, inspect, compare}: Props & {
  inspect: (id: string) => void; compare: (range: Pair) => void;
}) {
  const [author, setAuthor] = useState('');
  const [text, setText] = useState('');
  const [id, select] = useState('');
  const [details, show] = useState<Pair>();
  const list = commits.filter(c => (!author || c.author === author) && (c.summary + ' ' + c.id).toLowerCase().includes(text.toLowerCase()));
  const active = list.find(c => c.id === id) ?? list[0];
  return <div className="spread">
    <div className="paper">
      <div className="toolbar"><h1>Checkpoints</h1>
        <input type="search" aria-label="Filter checkpoints" placeholder="Filter checkpoints" value={text} onChange={e => setText(e.target.value)}/>
        <select aria-label="Filter by author" value={author} onChange={e => setAuthor(e.target.value)}>
          <option value="">All authors</option>{[...new Set(commits.map(c => c.author))].map(a => <option key={a}>{a}</option>)}
        </select>
      </div>
      {!list.length && <p>{commits.length ? 'No matching checkpoints.' : 'Reading history…'}</p>}
      {list.map((c,i) => <div key={c.id}>
        {(!i || day(list[i-1]) !== day(c)) && <h2 className="kicker day">{day(c)}</h2>}
        <article className="event" data-selected={c === active}>
          <time>{new Date(c.created).toLocaleTimeString(undefined,{hour:'numeric',minute:'2-digit'})}</time>
          <div><button className="summary" aria-pressed={c === active} onClick={() => select(c.id)}>
            <strong>{c.summary}</strong><small>{c.author}　·　{short(c.id)}</small>
          </button>
          <button onClick={() => inspect(c.id)}>Inspect checkpoint</button>
          <button onClick={() => show(range(c))}>View changes</button></div>
        </article>
      </div>)}
    </div>
    {active && <aside className="inspector">
      <h2 className="kicker">Checkpoint　<code title={active.id}>{short(active.id)}</code></h2>
      <h2>{active.summary}</h2><small>{active.author} · {time(active.created)}</small>
      {active.git?.revision && <p>Git {short(active.git.revision)} · {active.git.dirty ? 'Modified' : active.git.dirty == null ? 'Unknown state' : 'Clean'}</p>}
      {!!active.parents.length && <small>Based on {active.parents.map(short).join(' + ')}</small>}
      <hr/><h2 className="kicker">What changed</h2>
      <Changes base={base} head={head} pair={range(active)} more={() => show(range(active))}/>
      <button onClick={() => inspect(active.id)}>Open checkpoint <ArrowRight size={15}/></button>
      {active.id !== head && <button onClick={() => compare({from:active.id,to:head})}>Compare with current</button>}
      <button className="button primary" onClick={() => compare(range(active))}>Compare versions <ArrowRight size={15}/></button>
    </aside>}
    {details && <Comparison {...{base, head, ...details}} close={() => show(undefined)}/>}
  </div>;
}

function Changes({base,head,pair,more}: Omit<Props,'commits'> & {pair:Pair;more:()=>void}) {
  const {data,error} = useQuery<History>(base+'/history',{pin:head,...pair,limit:6});
  return error ? <p role="alert">{error}</p> : <>
    {data?.changes.map((line,i) => <p className="change" key={i}>{line.replace(/ [0-9a-f]{32,64} /g,' ')}</p>)}
    {data && data.changes.length >= 6 && <button onClick={more}>See all changes</button>}
  </>;
}

type Fields = Record<string,string | undefined>;
type Item = {name:string; fields:Fields};
function index(snapshot: Snapshot) {
  const items = new Map<string,Item>();
  const lookup = new Map(snapshot.records.map(r => [r.id,r]));
  // A correction retains its original lesson's identity across either comparison direction.
  for (const r of snapshot.records) {
    if (!r.active) continue;
    let root = r;
    while (root.supersedes && lookup.has(root.supersedes)) root = lookup.get(root.supersedes)!;
    const key = 'lesson/' + root.id;
    const existing = items.get(key);
    if (existing) {existing.fields.Specialists += ', ' + r.specialist; continue;}
    items.set(key,{name:r.specialist, fields:{
      Lesson:r.text, Type:r.kind, Decision:r.decision, Outcome:r.outcome,
      'Required facts':r.when && JSON.stringify(r.when, null, 2), Origin:r.origin, Evidence:r.basis, 'Applies when':r.appliesWhen, 'How to verify':r.check,
      Limitations:r.limitations, Sources:r.sources.join('\n'), Specialists:r.specialist, Author:r.author, Revision:r.id
    }});
  }
  for (const t of snapshot.topics) items.set('topic/'+t.id,{name:t.name,fields:{
    Specialist:t.name, Description:t.description, Parent:t.parent, Aliases:t.aliases.join(', '), Paths:t.paths.join('\n')
  }});
  return items;
}

function difference(before: Snapshot, after: Snapshot) {
  const a = index(before), b = index(after);
  return [...new Set([...a.keys(),...b.keys()])].flatMap(key => {
    const old = a.get(key), next = b.get(key);
    const fields = Object.keys((next ?? old)!.fields).filter(k => old?.fields[k] !== next?.fields[k] &&
      (old?.fields[k] || next?.fields[k]));
    return fields.length ? [{key, old, next, fields}] : [];
  });
}

export function Compare({base,commits,pair,setPair,head}: Props & {pair?:Pair;setPair:(p:Pair)=>void}) {
  const {from,to} = pair ?? range(commits[0]);
  const before = useSnapshot(base,from), after = useSnapshot(base,to);
  const [split, setSplit] = useState(true);
  const [cursor, move] = useState(0);
  const changes = useMemo(() => before.data && after.data ? difference(before.data,after.data) : [],[before.data,after.data]);
  const change = changes[cursor];
  function pick(next:Pair) {move(0);setPair(next);}
  const options = <><option value="empty">Empty checkpoint</option>{commits.map(c =>
    <option key={c.id} value={c.id}>{time(c.created)}　{short(c.id)}　{clip(c.summary)}</option>)}</>;
  const error = before.error || after.error;
  const [raw, show] = useState(false);
  return <div className="paper compare">
    <div className="toolbar"><h1>Compare</h1>
      <button aria-pressed={split} onClick={() => setSplit(true)}>Split</button>
      <button aria-pressed={!split} onClick={() => setSplit(false)}>Unified</button></div>
    <div className="pair">
      <select aria-label="Before checkpoint" value={from} onChange={e => pick({from:e.target.value,to})}>{options}</select>
      <button aria-label="Swap checkpoints" onClick={() => pick({from:to,to:from})}><ArrowRightLeft size={17}/></button>
      <select aria-label="After checkpoint" value={to} onChange={e => pick({from,to:e.target.value})}>{options}</select>
    </div>
    {error ? <p role="alert">{error}</p> : !before.data || !after.data ? <p role="status">Comparing checkpoints…</p> :
      !change ? <p>No lesson or specialist changes.</p> : <>
      <div className="toolbar steps"><select aria-label="Changed item" value={cursor} onChange={e => move(Number(e.target.value))}>
        {changes.map(({key,old,next},i) => <option key={key} value={i}>{old ? next ? 'Updated' : 'Removed' : 'Added'} · {(next ?? old)!.name} · {clip((next ?? old)!.fields.Lesson || 'Specialist')}</option>)}
      </select>
      <button aria-label="Previous change" disabled={!cursor} onClick={() => move(cursor-1)}><ChevronUp size={16}/></button>
      <button aria-label="Next change" disabled={cursor+1 === changes.length} onClick={() => move(cursor+1)}><ChevronDown size={16}/></button>
      {cursor+1} of {changes.length}</div>
      <div className={split ? 'diff split' : 'diff'}>
        {split && <><h2 className="kicker">Before　/　{change.old?.name || 'Absent'}</h2><h2 className="kicker">After　/　{change.next?.name || 'Absent'}</h2></>}
        {change.fields.map(field => <div className="field" key={field}>
          <h3>{field}</h3>
          <div className="removed">{change.old?.fields[field] && <del>−　{change.old.fields[field]}</del>}</div>
          <div className="added">{change.next?.fields[field] && <ins>+　{change.next.fields[field]}</ins>}</div>
        </div>)}
      </div>
    </>}
    <button className="sp-chip" onClick={() => show(true)}>Checkpoint details</button>
    {raw && <Comparison {...{base,head,from,to}} close={() => show(false)}/>}
  </div>;
}
