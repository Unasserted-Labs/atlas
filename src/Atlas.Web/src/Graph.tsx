import { useMemo, useRef, useState } from 'react';
import { ArrowUpRight, FileText, Folder, Maximize, Minus, Plus } from 'lucide-react';
import { useQuery } from './api';
import type { Catalog, Specialist } from './Specialists';
import type { Lesson, VersionedLesson } from './Proposal';
import './graph.css';

const clip = (s: string, n = 42) => s.length > n ? s.slice(0,n).trimEnd() + '…' : s;
type Node = {key:string; label:string; lesson?:Lesson; neighbors:Set<string>};
const topic = (id:string) => 'specialist/' + id;
function network(specialists: Specialist[], records: VersionedLesson[]) {
  const nodes = new Map<string,Node>();
  function join(a:string,b:string) {
    const left = nodes.get(a), right = nodes.get(b);
    if (!left || !right) return;
    left.neighbors.add(b);
    right.neighbors.add(a);
  }
  for (const s of specialists) nodes.set(topic(s.id),{key:topic(s.id),label:s.name,neighbors:new Set()});
  for (const s of specialists) if (s.parentId) join(topic(s.id),topic(s.parentId));
  for (const {lesson} of records) if (lesson.status === 'accepted') {
    nodes.set(lesson.id,{key:lesson.id,label:lesson.title,lesson,neighbors:new Set()});
    for (const id of lesson.specialists ?? []) join(lesson.id,topic(id));
  }
  return nodes;
}

function layout(nodes:Map<string,Node>, center:string, depth:number) {
  const positions = new Map([[center,{x:0,y:0}]]);
  let frontier = [center];
  let radius = 0;
  for (let level=1; level<=depth; level++) {
    const ring = [...new Set(frontier.flatMap(k => [...nodes.get(k)!.neighbors]))].filter(k => !positions.has(k));
    // A crowded inner ring can already be wider than the default next ring.
    radius = Math.max(radius + 155, ring.length * 25);
    ring.forEach((key,i) => {
      const angle = 2*Math.PI*i/ring.length - Math.PI/4;
      positions.set(key,{x:Math.cos(angle)*radius*1.22, y:Math.sin(angle)*radius});
    });
    frontier = ring;
  }
  return [...positions].map(([key,p]) => ({...nodes.get(key)!,...p,edges:[...nodes.get(key)!.neighbors]
    .filter(k => positions.has(k) && k < key).map(k => positions.get(k)!)}));
}

export function Graph({base, refresh, records, selected, open, page, pages, filtered}: {
  base:string; refresh:number; records:VersionedLesson[]; selected?:string; open:(id:string)=>void;
  page:number; pages:number; filtered:boolean;
}) {
  const {data, error} = useQuery<Catalog>(base + '/catalog', {}, refresh);
  const nodes = useMemo(() => network(data?.specialists ?? [],records),[data,records]);
  const [focus, setFocus] = useState('');
  const [depth, levels] = useState(2);
  const [zoom, scale] = useState(1);
  const [pan, move] = useState({x:0,y:0});
  const drag = useRef<{x:number;y:number}|undefined>(undefined);
  const node = nodes.get(focus) ?? nodes.get(selected ?? '') ?? nodes.values().next().value;
  const points = useMemo(() => node ? layout(nodes,node.key,depth) : [],[nodes,node,depth]);
  if (error) return <p className="sp-page" role="alert">{error}</p>;
  if (!data) return <p className="sp-page" role="status">Reading specialists…</p>;
  if (!node) return <main className="empty-knowledge"><h2>No connections yet</h2>
    <p>Link a proposal to a specialist. After review, accepted records on the current page appear here.</p>
  </main>;
  const extentX = Math.max(280,...points.map(p => Math.abs(p.x)+140));
  const extentY = Math.max(210,...points.map(p => Math.abs(p.y)+40));
  function reset() {scale(1);move({x:0,y:0});}
  function select(key:string) {setFocus(key);reset();}
  return <main className="spread">
    <div className="paper graph">
      <div className="toolbar"><h1>Knowledge graph</h1>
        <select aria-label="Center graph on" value={node.key} onChange={e => select(e.target.value)}>
          {[...nodes.values()].map(n => <option key={n.key} value={n.key}>{n.label}</option>)}
        </select>
        <select aria-label="Graph depth" value={depth} onChange={e => {levels(Number(e.target.value)); reset();}}>
          <option value={1}>1 hop</option><option value={2}>2 hops</option><option value={3}>3 hops</option>
        </select>
      </div>
      <p>Folder specialists and accepted records from {filtered ? 'filtered results' : 'Records'}
        {pages > 1 && ' · Page ' + page + ' of ' + pages}</p>
      <div className="canvas" onPointerDown={e => {
        if ((e.target as Element).closest('[role=button]')) return;
        e.currentTarget.setPointerCapture(e.pointerId); drag.current={x:e.clientX-pan.x,y:e.clientY-pan.y};
      }} onPointerMove={e => {if (drag.current) move({x:e.clientX-drag.current.x,y:e.clientY-drag.current.y});}}
        onLostPointerCapture={() => {drag.current=undefined;}}>
        <svg aria-label="Specialists and records" viewBox={[-extentX,-extentY,extentX*2,extentY*2].join(' ')}
          style={{transform:'translate('+pan.x+'px,'+pan.y+'px) scale('+zoom+')'}}>
          {points.map(p => <g key={p.key}>{p.edges.map((q,i) =>
            <path key={i} d={'M'+p.x+' '+p.y+' C'+p.x+' '+(p.y+q.y)/2+' '+q.x+' '+(p.y+q.y)/2+' '+q.x+' '+q.y}
              stroke="var(--dim)" fill="none"/>)}</g>)}
          {points.map(p => <g key={p.key} role="button" aria-label={p.label} tabIndex={0}
            transform={'translate('+p.x+' '+p.y+')'} onClick={() => select(p.key)}
            onKeyDown={e => {if (e.key === 'Enter' || e.key === ' ') {e.preventDefault();select(p.key);}}}>
            <title>{p.label}</title>
            {p === points[0] && <circle r="28" fill="var(--accent)" opacity=".14"/>}
            <circle r={p === points[0] ? 12 : p.lesson ? 6 : 9}
              fill={p === points[0] ? 'var(--accent)' : p.lesson ? 'var(--dim)' : 'var(--fg)'}/>
            <text y={-18} textAnchor="middle">{clip(p.label,22)}</text>
          </g>)}
        </svg>
      </div>
      <div className="sp-actions">
        <button aria-label="Zoom out" onClick={() => scale(Math.max(.5,zoom-.25))}><Minus size={15}/></button>{Math.round(zoom*100)}%
        <button aria-label="Zoom in" onClick={() => scale(Math.min(5,zoom+.25))}><Plus size={15}/></button>
        <button aria-label="Fit graph" onClick={reset}><Maximize size={15}/></button><small>● Specialist　∙ Record</small>
      </div>
    </div>
    <aside className="inspector">
      <h2 className="kicker">Selected {node.lesson ? 'record' : 'specialist'}</h2>
      <h2>{clip(node.label,90)}</h2>
      {node.lesson && <small>{node.lesson.scope} · {node.lesson.kind}</small>}
      {node.label.length > 90 && <p>{node.label}</p>}
      <hr/><h2 className="kicker">Connections</h2>
      {[...node.neighbors].map(k => {
        const neighbor = nodes.get(k)!;
        return <button key={k} onClick={() => select(k)}>{neighbor.lesson ? <FileText size={15}/> : <Folder size={15}/>}{clip(neighbor.label)}</button>;
      })}
      {node.lesson && <>
        <hr/><h2 className="kicker">Evidence</h2>
        <p>{node.lesson.evidence}</p>
        <button className="button primary" onClick={() => open(node.key)}>Open record <ArrowUpRight size={15}/></button>
      </>}
    </aside>
  </main>;
}
