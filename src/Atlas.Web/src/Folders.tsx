import { useEffect, useState } from 'react';
import { ArrowLeft, BookOpen, Check, ChevronDown, Folder, FolderOpen, FolderPlus, Monitor, X } from 'lucide-react';
import { errorMessage, post } from './api';
import { DesktopControls, type Desktop } from './Desktop';
import { Modal } from './Dialogs';
import { Records } from './Records';
import { useQuery, type Project } from './projectApi';
import { applyTheme, readTheme, type ThemeMode } from './theme';

export type Folder = {id: string; name: string; root: string};
type OpenResult = {needsInit: true; root?: string} | {needsInit: false; folder: Folder; warning?: string};
type Opened = (folder: Folder, warning?: string) => void;

function lastFolder() {
  try {return localStorage.getItem('atlas.folder');} catch {return null;}
}

export function Folders({desktop, loaded}: {desktop?: Desktop; loaded: () => void}) {
  const [revision, refresh] = useState(0);
  const {data, error} = useQuery<{folders: Folder[]}>('/folders', undefined, revision);
  const [active, setActive] = useState(lastFolder);
  const [dialog, show] = useState<'open' | 'switch' | 'access'>();
  const [warning, warn] = useState('');
  const folder = data?.folders.find(f => f.id === active) ?? data?.folders[0];
  useEffect(() => {
    if (data || error) loaded();
  }, [data, error, loaded]);

  function select(next?: Folder, message = '') {
    setActive(next?.id ?? null);
    try {
      if (next) localStorage.setItem('atlas.folder', next.id);
      else localStorage.removeItem('atlas.folder');
    } catch { /* The host still remembers the list of folders. */ }
    show(undefined);
    warn(message);
  }

  const open = <OpenFolder desktop={desktop} close={folder ? () => show(undefined) : undefined}
    opened={(next, message) => {select(next, message); refresh(n => n + 1);}}/>;
  return <div className="folders">
    <header className="folder-mast">
      <div className="sp-brand"><BookOpen size={24}/> Atlas</div>
      {folder && <>
        <button className="folder-current" aria-label="Switch folder" title={folder.root} onClick={() => show('switch')}>
          <FolderOpen size={19}/><span><strong>{folder.name}</strong><small>{folder.root}</small></span><ChevronDown size={16}/>
        </button>
        <button aria-label="Open folder" title="Open folder" onClick={() => show('open')}>
          <FolderPlus size={17}/><span>Open folder</span>
        </button>
      </>}
      <div className="folder-tools">
        {!folder && <button onClick={() => show('access')}>Manage agent access</button>}
        <MigrationNotice/>
        <div className="folder-theme"><Monitor size={16} aria-hidden="true"/>
          <select aria-label="Appearance" defaultValue={readTheme()} onChange={e => applyTheme(e.target.value as ThemeMode)}>
            <option value="system">System theme</option><option value="dark">Dark theme</option><option value="light">Light theme</option>
          </select>
        </div>
        {desktop && <DesktopControls desktop={desktop}/>}
      </div>
    </header>
    {error ? <main className="empty-knowledge"><p role="alert">Could not load folders. {error}</p>
      <button className="button secondary" onClick={() => refresh(n => n + 1)}>Retry</button></main> :
      !data ? <p className="sp-page" role="status">Loading folders…</p> :
      !folder ? open : <>
        {warning && <div className="folder-notice" role="alert">{warning}
          <button aria-label="Dismiss warning" onClick={() => warn('')}><X size={16}/></button>
        </div>}
        <Records key={folder.id} {...{folder, desktop}}/>
        {dialog === 'open' && open}
        {dialog === 'switch' && <SwitchFolder folders={data.folders} current={folder} select={select} manage={() => show('access')}
          close={() => show(undefined)} open={() => show('open')} removed={id => {
            select(id === folder.id ? data.folders.find(f => f.id !== id) : folder);
            refresh(n => n + 1);
          }}/>}
      </>}
    {dialog === 'access' && <ManageAccess close={() => show(undefined)}
      changed={() => {if (folder) refresh(n => n + 1);}}/>}
  </div>;
}

// Connections can outlive a bookmark or even the folder itself. Never open a store to revoke access.
function ManageAccess({close, changed}: {close: () => void; changed: () => void}) {
  const [revision, reload] = useState(0);
  const {data, error} = useQuery<{projects: Project[]}>('/projects', undefined, revision);
  const [selected, select] = useState<Project>();
  const [busy, wait] = useState(false);
  const [failure, fail] = useState('');
  async function revoke(project: Project) {
    wait(true); fail('');
    try {
      await post('/projects/' + project.id + '/delete');
      select(undefined);
    } catch (e) {fail(errorMessage(e));}
    finally {wait(false); reload(n => n + 1); changed();}
  }
  return <Modal title={selected ? 'Disconnect project?' : 'Manage agent access'} onClose={() => {if (!busy) close();}}>
    {selected ? <div className="form-fields">
      <div className="sp-original"><strong>{selected.name}</strong><p>{selected.root}</p></div>
      <p>This revokes agent access and removes unmodified ATLAS entries from untracked Codex settings.
        Records and Git history stay in place.</p>
      {failure && <p role="alert">{failure}</p>}
      <div className="sp-actions">
        <button className="button secondary" disabled={busy} onClick={() => {select(undefined); fail('');}}>Cancel</button>
        <button className="button primary" disabled={busy} onClick={() => void revoke(selected)}>Revoke access</button>
      </div>
    </div> : error ? <p role="alert">{error}</p> : !data ? <p role="status">Checking agent access…</p> :
      !data.projects.length ? <p>No agent connections on this device.</p> :
      <div className="folder-list">{data.projects.map(p => <div key={p.id}>
        <span><strong>{p.name}</strong><small>{p.root}</small>
          <small>{p.paused ? 'Paused' : p.writable ? 'Agents can propose' : 'Agents read only'}</small></span>
        <button className="sp-chip danger" aria-label={'Disconnect ' + p.name} onClick={() => select(p)}>Disconnect</button>
      </div>)}</div>}
  </Modal>;
}

function MigrationNotice() {
  const {data} = useQuery<{projects: {name: string; root: string; source: string}[]}>('/migrations');
  const [open, show] = useState(false);
  if (!data?.projects.length) return null;
  return <>
    <button className="sp-chip" onClick={() => show(true)}>Review migration</button>
    {open && <Modal title="Migrate private checkpoints" onClose={() => show(false)}>
      <div className="form-fields">
        <p>These connections use an earlier format. Preview each migration into a new private folder, then review
          the plan before adding <code>--apply</code>. Open the result in ATLAS and set up any access you need.</p>
        <pre>Atlas migrate --from SOURCE --to NEW_FOLDER</pre>
        {data.projects.map(project => <div key={project.root} className="sp-original">
          <strong>{project.name}</strong><p>{project.root}</p>Source · <code>{project.source}</code>
        </div>)}
      </div>
    </Modal>}
  </>;
}

function OpenFolder({desktop, opened, close}: {
  desktop?: Desktop; opened: Opened; close?: () => void;
}) {
  const [path, setPath] = useState('');
  const [confirm, setConfirm] = useState('');
  const [error, fail] = useState('');
  const [busy, wait] = useState(false);

  async function run(action: () => Promise<void>) {
    if (busy) return;
    wait(true); fail('');
    try {await action();} catch (e) {fail(errorMessage(e));} finally {wait(false);}
  }
  function check(initialize: boolean) {
    void run(async () => {
      const result = await post<OpenResult>('/folders', {root: path, initialize});
      if (result.needsInit) setConfirm(result.root ?? path);
      else opened(result.folder, result.warning);
    });
  }

  const title = confirm ? 'Initialize this folder?' : 'Open an ATLAS folder';
  const fields = <div className="form-fields">
    {confirm ? <>
      <p>ATLAS couldn’t find a store here.</p>
      <code className="sp-original">{confirm}</code>
      <p>Initialization creates <code>.atlas/</code> and adds instructions to <code>AGENTS.md</code> and
        any existing <code>CLAUDE.md</code>.</p>
      <p>ATLAS reuses the containing Git repository or creates a local one with an initial commit of
        store metadata. Review the generated files before sharing them.</p>
      <div className="sp-actions">
        <button className="button secondary" disabled={busy} onClick={() => {setConfirm(''); fail('');}}>
          <ArrowLeft size={15}/>Back
        </button>
        <button className="button primary" disabled={busy} onClick={() => check(true)}>Initialize .atlas</button>
      </div>
    </> : <>
      <p>Choose a trusted local folder or its <code>.atlas</code> directory. You can also start a new store in
        a folder you already have.</p>
      <form className="form-fields" onSubmit={e => {e.preventDefault(); check(false);}}>
        <div className="folder-field">
          <label htmlFor="folder-path">Folder path</label>
          <div>
            <input id="folder-path" name="root" data-autofocus autoComplete="off" spellCheck={false} required
              maxLength={4096} disabled={busy} value={path} placeholder="Enter the full path to a folder"
              onChange={e => {setPath(e.target.value); fail('');}}/>
            {desktop && <button type="button" className="button secondary" aria-label="Browse for folder" disabled={busy}
              onClick={() => void run(async () => {
                const picked = await desktop.call('chooseFolder');
                if (picked) setPath(picked);
              })}><FolderOpen size={16}/>Browse…</button>}
          </div>
        </div>
        <div><button className="button primary" disabled={busy || !path.trim()}><FolderOpen size={16}/>Open folder</button></div>
      </form>
    </>}
    {error && <div role="alert">{error}</div>}
  </div>;
  return close ? <Modal title={title} onClose={() => {if (!busy) close();}}>{fields}</Modal> :
    <main className="folder-start paper">
      <FolderOpen size={42}/>
      <h1>{title}</h1>
      {fields}
      <footer>Records live in Markdown files in <code>.atlas/records/</code>. Commit changes with Git to
        keep a timeline. You can enable MCP and Codex later in Agent tools.</footer>
    </main>;
}

function SwitchFolder({folders, current, select, close, open, manage, removed}: {
  folders: Folder[]; current: Folder; select: Opened; close: () => void; open: () => void; manage: () => void; removed: (id: string) => void;
}) {
  const [target, forget] = useState<Folder>();
  const [busy, wait] = useState(false);
  const [error, fail] = useState('');
  async function remove(id: string) {
    wait(true);
    try {
      await post('/folders/' + id + '/remove');
      removed(id);
    } catch (e) {fail(errorMessage(e)); wait(false);}
  }
  return <Modal title={target ? 'Forget this folder?' : 'Switch folder'} onClose={() => {if (!busy) close();}}>
    {target ? <div className="form-fields">
      <code className="sp-original">{target.root}</code>
      <p>Remove this folder from the list on this device. All files and Git history stay on disk. Any agent access stays active until you revoke it under Manage agent access.</p>
      {error && <div role="alert">{error}</div>}
      <div className="sp-actions">
        <button className="button secondary" disabled={busy} onClick={() => {forget(undefined); fail('');}}>Cancel</button>
        <button className="button primary" disabled={busy} onClick={() => void remove(target.id)}>Forget folder</button>
      </div>
    </div> : <>
      <nav aria-label="Folders" className="folder-list">
        {folders.map(f => <div key={f.id}>
          <button aria-label={f.name} aria-current={f.id === current.id || undefined} onClick={() => select(f)}>
            <Folder size={17}/><span><strong>{f.name}</strong><small>{f.root}</small></span>
            {f.id === current.id && <Check size={16}/>}
          </button>
          <button aria-label={'Forget ' + f.name} title="Forget folder" onClick={() => forget(f)}><X size={16}/></button>
        </div>)}
      </nav>
      <div className="sp-actions">
        <button className="button secondary" onClick={open}><FolderPlus size={16}/>Open folder</button>
        <button onClick={manage}>Manage agent access</button>
      </div>
    </>}
  </Modal>;
}
