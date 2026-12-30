import { useMemo, useRef, useState } from 'react';
import { ArrowUpRight, FileText, Folder, Maximize, Minus, Plus } from 'lucide-react';
import { accepted, type Entry, type Specialist } from './projectApi';
import { clip } from './snapshot';

type Node = {key:string; label:string; lesson?:Entry; neighbors:Set<string>};
const topic = (name:string) => 'specialist/' + name;
function network(specialists: Specialist[], records: Entry[]) {
  const nodes = new Map<string,Node>();
  function join(a:string,b:string) {
    nodes.get(a)?.neighbors.add(b);
    nodes.get(b)?.neighbors.add(a);
  }
  for (const s of specialists) nodes.set(topic(s.name),{key:topic(s.name),label:s.name,neighbors:new Set()});
  for (const s of specialists) if (s.parent) join(topic(s.name),topic(s.parent));
  for (const r of records) if (accepted(r)) {
    if (!nodes.has(r.id)) nodes.set(r.id,{key:r.id,label:r.text,lesson:r,neighbors:new Set()});
    join(r.id,topic(r.specialist));
  }
  return nodes;
}

function layout(nodes:Map<string,Node>, center:string, depth:number) {
  const positions = new Map([[center,{x:0,y:0}]]);
  let frontier = [center];
  for (let level=1; level<=depth; level++) {
    const ring = [...new Set(frontier.flatMap(k => [...nodes.get(k)!.neighbors]))].filter(k => !positions.has(k));
    const radius = Math.max(level * 155, ring.length * 25);
    ring.forEach((key,i) => {
      const angle = 2*Math.PI*i/ring.length - Math.PI/4;
      positions.set(key,{x:Math.cos(angle)*radius*1.22, y:Math.sin(angle)*radius});
    });
    frontier = ring;
  }
  return [...positions].map(([key,p]) => ({...nodes.get(key)!,...p,edges:[...nodes.get(key)!.neighbors]
    .filter(k => positions.has(k) && k < key).map(k => positions.get(k)!)}));
}

export function Graph({specialists,records,selected,open}: {
  specialists:Specialist[];records:Entry[];selected?:Entry;open:(entry:Entry)=>void;
}) {
  const nodes = useMemo(() => network(specialists,records),[specialists,records]);
  const [focus, setFocus] = useState('');
  const [depth, levels] = useState(2);
  const [zoom, scale] = useState(1);
  const [pan, move] = useState({x:0,y:0});
  const drag = useRef<{x:number;y:number}|undefined>(undefined);
  const node = nodes.get(focus) ?? nodes.get(selected?.id ?? '') ?? nodes.values().next().value;
  const points = useMemo(() => node ? layout(nodes,node.key,depth) : [],[nodes,node,depth]);
  if (!node) return <p>No connections yet.</p>;
  const extentX = Math.max(280,...points.map(p => Math.abs(p.x)+140));
  const extentY = Math.max(210,...points.map(p => Math.abs(p.y)+40));
  function reset() {scale(1);move({x:0,y:0});}
  function select(key:string) {setFocus(key);reset();}
  return <div className="spread">
    <div className="paper graph">
      <div className="toolbar"><h1>Knowledge graph</h1>
        <select aria-label="Graph depth" value={depth} onChange={e => {levels(Number(e.target.value)); reset();}}>
          <option value={1}>1 hop</option><option value={2}>2 hops</option><option value={3}>3 hops</option>
        </select>
      </div>
      <div className="canvas" onPointerDown={e => {
        if ((e.target as Element).closest('[role=button]')) return;
        e.currentTarget.setPointerCapture(e.pointerId); drag.current={x:e.clientX-pan.x,y:e.clientY-pan.y};
      }} onPointerMove={e => {if (drag.current) move({x:e.clientX-drag.current.x,y:e.clientY-drag.current.y});}}
        onLostPointerCapture={() => {drag.current=undefined;}}>
        <svg aria-label="Specialists and lessons" viewBox={[-extentX,-extentY,extentX*2,extentY*2].join(' ')}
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
        <button aria-label="Fit graph" onClick={reset}><Maximize size={15}/></button><small>● Specialist　∙ Lesson</small>
      </div>
    </div>
    <aside className="inspector">
      <h2 className="kicker">Selected {node.lesson ? 'lesson' : 'specialist'}</h2>
      <h2>{clip(node.label,90)}</h2>
      {node.lesson && <small>{node.lesson.specialist} · {node.lesson.kind}</small>}
      {node.label.length > 90 && <p>{node.label}</p>}
      <hr/><h2 className="kicker">Connections</h2>
      {[...node.neighbors].map(k => {
        const neighbor = nodes.get(k)!;
        return <button key={k} onClick={() => select(k)}>{neighbor.lesson ? <FileText size={15}/> : <Folder size={15}/>}{clip(neighbor.label)}</button>;
      })}
      {!!node.lesson?.sources.length && <><hr/><h2 className="kicker">Evidence</h2>
        {node.lesson.sources.map(s => <code key={s}>{s}</code>)}</>}
      {node.lesson && <button className="button primary" onClick={() => open(node.lesson!)}>Open lesson <ArrowUpRight size={15}/></button>}
    </aside>
  </div>;
}
