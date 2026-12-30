import { useEffect, useRef, useState } from 'react';
import { BookOpen, FileQuestion, FolderOpen, X } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { useDesktop } from './Desktop';
import { Modal } from './Dialogs';
import type { Entry, Page } from './projectApi';

export function Compact({base, head, name, refresh}: {base:string; head:string; name:string; refresh:()=>void}) {
  const [show, notify] = useState(false);
  useEffect(() => {
    let seen = head;
    const ctl = new AbortController();
    let timer: number;
    async function poll() {
      try {
        const tip = await request<Page>(base+'/tip',{method:'POST',body:'{"pin":"latest"}',signal:ctl.signal});
        if (seen !== tip.head && !ctl.signal.aborted) {
          seen = tip.head;
          notify(seen !== head);
          if (seen !== head && document.hidden && window.frameDesktop?.ready) await window.frameDesktop.call('notify');
        }
      } catch { /* A sleeping or disconnected host can retry on the next tick. */ }
      if (!ctl.signal.aborted) timer = window.setTimeout(poll,15000);
    }
    timer = window.setTimeout(poll,15000);
    return () => {ctl.abort(); clearTimeout(timer);};
  },[base,head]);
  useEffect(() => {
    if (!show) return;
    const t = setTimeout(() => notify(false),9000);
    return () => clearTimeout(t);
  },[show]);
  return show ? <div className="compact" role="status">
    <BookOpen size={22}/><div><strong>Atlas　·　{name}</strong><p>Project knowledge changed</p></div>
    <button onClick={refresh}>Checkpoints</button><button aria-label="Dismiss notification" onClick={() => notify(false)}><X size={15}/></button>
  </div> : null;
}

type Task = {base:string; head:string; root:string; entry:Entry; source:string};
type Done = (saved:boolean)=>void;
export function RepairButton({task,refresh}: {task: Task;refresh:()=>void}) {
  const [fallback, show] = useState(false);
  const [channel, connect] = useState('');
  const opened = useRef(task);
  const latest = useRef(refresh);
  latest.current = refresh;
  useEffect(() => {
    if (!channel) return;
    const bus = new BroadcastChannel(channel);
    const timeout = setTimeout(() => {connect('');show(true);},5000);
    bus.onmessage = ({data}) => {
      if (data === 'ready') {clearTimeout(timeout);bus.postMessage(opened.current);}
      if (data === 'saved') {connect('');latest.current();}
      if (data === 'cancel') connect('');
    };
    return () => {clearTimeout(timeout);bus.close();};
  },[channel]);
  return <>
    <button className="repair" onClick={async () => {
      try {
        const id = window.frameDesktop?.ready && 'BroadcastChannel' in window && await window.frameDesktop.call('focusTask');
        if (id) {if (id !== 'busy') {opened.current=task;connect(id);}return;}
      } catch { /* Browser and hosts without secondary windows use the same form inline. */ }
      show(true);
    }}>Missing · Repair link</button>
    {fallback && <Modal title="Did this file move?" onClose={() => show(false)}>
      <Repair task={task} done={saved => {show(false);if (saved) refresh();}}/>
    </Modal>}
  </>;
}

export function FocusWindow() {
  const desktop = useDesktop(true);
  const [task, set] = useState<Task>();
  const channel = location.hash.slice(1);
  useEffect(() => {
    if (!desktop || !channel || task) return;
    const bus = new BroadcastChannel(channel);
    bus.onmessage = e => set(e.data);
    const timer = setInterval(() => bus.postMessage('ready'),200);
    const timeout = setTimeout(() => {clearInterval(timer);void desktop.call('closeTask');},7000);
    return () => {clearInterval(timer);clearTimeout(timeout);bus.close();};
  },[desktop,channel,task]);
  return <main className="focus">
    <div className="sp-brand"><BookOpen size={20}/> Atlas</div><h1>Did this file move?</h1>
    {task ? <Repair task={task} done={saved => {
      const bus = new BroadcastChannel(channel);
      bus.postMessage(saved ? 'saved' : 'cancel'); bus.close();
      void desktop?.call('closeTask');
    }}/> : <p>Connecting to project…</p>}
  </main>;
}

function Repair({task,done}: {task:Task;done:Done}) {
  const {base,head,root,entry,source} = task;
  const [path,setPath] = useState('');
  const [busy, wait] = useState(false);
  const [error, fail] = useState('');
  const retry = useRef({path:'',key:''});
  const desktop = window.frameDesktop;
  return <form className="form-fields" onSubmit={async e => {
    e.preventDefault();wait(true);fail('');
    try {
      const next = path.trim().replaceAll('\\','/');
      if (!next || entry.sources.includes(next)) throw new Error('Choose a new file.');
      await post(base+'/evidence',{path:next});
      if (retry.current.path !== next) retry.current = {path:next,key:crypto.randomUUID()};
      const {specialist,text,appliesWhen,check,basis,limitations,decision,outcome,when,origin} = entry;
      await post(base+'/checkpoint',{expectedHead:head,retryKey:retry.current.key,summary:'Update evidence for '+specialist,
        changes:[{specialist,text,kind:'correction',appliesWhen,check,basis,limitations,supersedes:entry.id,
          decision,outcome,when,origin,
          sources:entry.sources.map(s => s === source ? next : s)}]});
      done(true);
    } catch (err) {fail(errorMessage(err));wait(false);}
  }}>
    <p>Atlas couldn’t find this evidence for {entry.specialist} in the current checkout.</p>
    <div className="source"><FileQuestion size={16}/><code>{source}</code></div>
    <div className="folder-field"><label htmlFor="replacement">Replacement file</label><div>
      <input data-autofocus id="replacement" placeholder="Project-relative path" required maxLength={512} value={path} onChange={e => setPath(e.target.value)}/>
      {desktop?.ready && location.search === '?focus=repair' && <button type="button" disabled={busy} onClick={async () => {
        try {
          const value = (await desktop.call('chooseFile'))?.replaceAll('\\','/');
          if (!value) return;
          const prefix = root.replaceAll('\\','/').replace(/\/$/,'')+'/';
          if (!value.startsWith(prefix)) {fail('Choose a file inside this project.');return;}
          setPath(value.slice(prefix.length));fail('');
        } catch {fail('Enter a project-relative path.');}
      }}><FolderOpen size={16}/>Browse</button>}
    </div></div>
    <small>Accepts a correction for every linked specialist. The original checkpoint remains available.</small>
    {error && <p role="alert">{error}</p>}
    <div className="sp-actions"><button type="button" disabled={busy} onClick={() => done(false)}>Later</button>
      <button className="button primary" disabled={busy}>Update link</button></div>
  </form>;
}
