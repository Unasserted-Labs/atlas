import { useEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { ArrowUpRight, FileText, GitCompare, Link2, Plus, Search } from 'lucide-react';
import { Directory, Evidence, LinkLesson, RecordEditor } from './Knowledge';
import { byline, kinds, short, time, useQuery, type Entry, type Overview, type Records } from './projectApi';
import { clip, unique, useHistory, useSnapshot } from './snapshot';
import { Graph } from './Graph';
import { Timeline, Compare, type Pair } from './Revisions';
import { Consult } from './Consult';
import { RepairButton } from './Footprints';

type View = 'Explorer' | 'Checkpoints' | 'Compare' | 'Graph';
interface Props {
  base: string; data: Overview; root: string; locked: boolean; tab: View;
  refresh: () => void; setup: () => void; inspect: (id: string) => void; setTab: (tab: View) => void;
}

export function Studio({base, data, root, locked, refresh, tab, setTab, setup, inspect}: Props) {
  const {head, specialists} = data;
  const [specialist, setSpecialist] = useState('');
  const [chosen, choose] = useState('');
  const [checking, check] = useState<Entry>();
  const [editing, edit] = useState<Entry | 'new'>();
  const [linking, link] = useState<Entry>();
  const [pair, setPair] = useState<Pair>();
  const [filters, filter] = useState({query:'', kind:'', includeHistory:false});
  const [offset, move] = useState(0);
  const search = useRef<HTMLInputElement>(null);
  useEffect(() => {
    function key(e: KeyboardEvent) {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k' && !document.querySelector('dialog[open]')) {
        e.preventDefault(); search.current?.select();
      }
    }
    window.addEventListener('keydown', key);
    return () => window.removeEventListener('keydown', key);
  }, []);
  const snapshot = useSnapshot(base, head);
  const history = useHistory(base, head);
  const records = snapshot.data?.records ?? [];
  const commits = history.data ?? [];
  const {query,kind,includeHistory} = filters;
  const matches = useQuery<Records>(base + '/find', {pin:head, offset, limit:20, specialist:specialist || undefined,
    query:query || undefined, kind:kind || undefined, includeHistory});
  const results = matches.data?.records ?? [];
  const current = results.find(r => r.id === chosen) ?? records.find(r => r.id === chosen && r.specialist === specialist) ?? results[0];
  const selected = records.find(r => r.id === current?.id && r.specialist === current.specialist);
  function scope(name: string) {
    setSpecialist(name); choose(''); move(0); setTab('Explorer');
  }
  function open(entry: Entry) {
    scope(entry.specialist); choose(entry.id);
    // Explicit graph or related-lesson navigation must reveal even a filtered-out item.
    filter({query:'',kind:'',includeHistory:!entry.active});
    if (search.current) search.current.value = '';
  }
  function compare(next: Pair) {setPair(next); setTab('Compare');}
  const add = !locked && <button className="button primary" onClick={() => edit('new')}><Plus size={15}/>Add lesson</button>;
  const problem = snapshot.error || history.error;
  return <>
    {createPortal(<form className="lookup" onSubmit={e => {
      e.preventDefault(); setTab('Explorer'); choose(''); move(0);
      filter({...filters,query:search.current!.value.trim()});
    }}>
      <button aria-label="Search"><Search size={17}/></button>
      <input ref={search} type="search" aria-label="Search expertise" placeholder={specialist ? 'Search ' + specialist : 'Search project knowledge'} maxLength={1000}
        onChange={e => {if (!e.target.value && query) {filter({...filters,query:''}); move(0); choose('');}}}/>
      <kbd>Ctrl K</kbd>
    </form>, document.getElementById('lookup')!)}
    {createPortal(<>
      <Directory topics={specialists} selected={specialist} select={scope}/>
      {tab === 'Explorer' && head !== 'empty' && <div className="lessons">
        <select aria-label="Filter by kind" value={kind} onChange={e => {filter({...filters,kind:e.target.value}); move(0); choose('');}}>
          <option value="">All kinds</option>
          {Array.from(new Set([...kinds, ...records.map(r => r.kind)])).map(k => <option key={k}>{k}</option>)}
        </select>
        <label className="checkbox-field"><input type="checkbox" checked={includeHistory}
          onChange={e => {filter({...filters,includeHistory:e.target.checked}); move(0); choose('');}}/>Include drafts and history</label>
        {results.map(r => <button key={r.id} title={r.text} aria-current={current?.id === r.id || undefined}
          onClick={() => choose(r.id)}><FileText size={14}/>{clip(r.text,28)}</button>)}
        <div className="sp-actions">
          {offset > 0 && <button onClick={() => {move(offset-20); choose('');}}>Previous</button>}
          {matches.data?.nextOffset != null && <button onClick={() => {move(matches.data!.nextOffset!); choose('');}}>Next</button>}
        </div>
      </div>}
    </>, document.getElementById('directory')!)}
    {tab === 'Explorer' && <Consult base={base} pin={head}/>}
    {problem && <p role="alert">{problem}</p>}
    {head === 'empty' ? <div className="empty-knowledge"><h2>No checkpoints on this branch</h2>
      <p>When Codex saves its first lesson, the specialist tree will appear here. You can also add a lesson yourself.</p>
      {add}<button className="button secondary" onClick={setup}>Check connection</button></div> :
    tab === 'Checkpoints' ? <Timeline {...{base, head, commits, inspect, compare}}/> :
    tab === 'Compare' ? history.data && <Compare {...{base, commits, pair, setPair, head}}/> :
    tab === 'Graph' ? <Graph {...{specialists, records, selected, open}}/> :
    <div className="spread">
      <div className="paper">
        <div className="sp-actions crumb"><small>Explorer　/　{specialist || current?.specialist || 'All lessons'}</small>{add}</div>
        {matches.error ? <p role="alert">{matches.error}</p> : !matches.data ? <p role="status">Reading checkpoint…</p> :
          !current ? <p>No matching lessons at this checkpoint. To see proposals, select Include drafts and history.</p> : selected && <article className="reader">
            <h1>{selected.title || selected.text}</h1>
            <div className="byline"><b>{selected.kind}</b> · {byline(selected)}</div>
            {selected.title && selected.title !== selected.text && <p>{selected.text}</p>}
            {query && <small>Matched {current.reason}</small>}
            {!checking && <>
              {selected.decision && <><h3>Decision</h3><p>{selected.decision} → {selected.outcome}</p></>}
              {selected.when && <><h3>Required facts</h3><pre>{JSON.stringify(selected.when, null, 2)}</pre></>}
              {selected.origin && <><h3>Origin</h3><p>{selected.origin}</p></>}
              {selected.appliesWhen && <><h3>Applies when</h3><p>{selected.appliesWhen}</p></>}
              {selected.basis && <><h3>Evidence</h3><p>{selected.basis}</p></>}
              {selected.check && <><h3>How to verify</h3><pre>{selected.check}</pre></>}
              {selected.limitations && <><h3>Limitations</h3><p>{selected.limitations}</p></>}
            </>}
            <Sources key={selected.id} {...{base, head, root, locked, refresh}} entry={selected}/>
            <div className="sp-actions">
              <button className="button secondary" onClick={() => check(selected)}>View evidence<ArrowUpRight size={14}/></button>
              {!locked && selected.active && <button onClick={() => link(selected)}><Link2 size={14}/>Link to specialist</button>}
            </div>
          </article>}
      </div>
      {selected && <aside className="inspector">
        <h2 className="kicker">Related lessons</h2>
        {unique(records.filter(r => r.active && r.id !== selected.id && (r.specialist === selected.specialist ||
          r.sources.some(s => selected.sources.includes(s))))).slice(0,5).map(r =>
            <button key={r.id} onClick={() => open(r)}><FileText size={15}/>{clip(r.text)}</button>)}
        <button onClick={() => setTab('Graph')}>View in graph <ArrowUpRight size={15}/></button>
        <hr/><h2 className="kicker">Revision history</h2>
        {commits.filter(c => c.created === selected.created || records.some(r => r.id === selected.supersedes && r.created === c.created))
          .map(c => <button className="revision" key={c.id} onClick={() => inspect(c.id)}>{c.summary}<small>{time(c.created)}</small></button>)}
        <button onClick={() => {const c = commits.find(c => c.created === selected.created) ?? commits[0];
          if (c) compare({from:c.parents[0] || 'empty',to:c.id});}} disabled={!commits.length}><GitCompare size={15}/>Compare versions</button>
        <hr/><small>Checkpoint　<code>{short(head)}</code></small>
      </aside>}
    </div>}
    {checking && <Evidence base={base} pin={head} specialist={checking.specialist} id={checking.id} close={() => check(undefined)}
      correct={locked ? undefined : entry => {check(undefined); edit(entry);}}/>}
    {editing && <RecordEditor base={base} initial={editing === 'new' ? undefined : editing}
      topics={specialists} selected={specialist} head={head} close={() => edit(undefined)} refresh={refresh}/>}
    {linking && <LinkLesson {...{base, head, refresh}} entry={linking} topics={specialists} close={() => link(undefined)}/>}
  </>;
}

function Sources({base,head,root,locked,refresh,entry}: Pick<Props,'base'|'root'|'locked'|'refresh'> & {head:string;entry:Entry}) {
  const {data,error} = useQuery<Records>(base + '/read',{pin:head,id:entry.id,specialist:entry.specialist});
  const record = data?.records[0];
  return <>
    {error && <p role="alert">{error}</p>}
    {record?.sourceChanged && <p className="sp-note">Source revision changed. Recheck this lesson.</p>}
    {!!entry.sources.length && <h3>Sources</h3>}
    {entry.sources.map(source => <div key={source} className="source"><FileText size={16}/><code>{source}</code>
      {record?.missingSources?.includes(source) && (locked || !entry.active ? <small>Unavailable</small> :
        <RepairButton task={{base, head, root, entry, source}} refresh={refresh}/>)}</div>)}
  </>;
}
