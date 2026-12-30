import { useEffect, useState } from 'react';
import { BookOpen, GitCompare, Check, CirclePause, Copy, FolderOpen, GitBranch, History, Monitor, Pause, Play, Plus, RefreshCw, Settings2, Waypoints } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { Modal } from './Dialogs';
import { DesktopControls, type Desktop } from './Desktop';
import { applyTheme, readTheme, type ThemeMode } from './theme';
import { short, time, useQuery, type Project, type ProjectSetup, type Overview, type Options } from './projectApi';
import { createPortal } from 'react-dom';
import { Branches } from './Knowledge';
import { Studio } from './Studio';
import { PortableLessons } from './PortableLessons';
import { Compact } from './Footprints';
import type { Folder } from './Folders';

const tabs = [['Explorer', FolderOpen], ['Graph', Waypoints], ['Timeline', History], ['Compare', GitCompare], ['Codex Desktop', Monitor], ['Project settings', Settings2]] as const;
type Tab = typeof tabs[number][0];
type Confirm = 'rotate' | 'delete';
type CodexStatus = {configured: boolean; managed: boolean; tracked?: boolean; manualConfig?: string; message?: string};

function SetupScope() {
  return <>Adds MCP and hooks to this folder’s <code>.codex/config.toml</code>. ATLAS skips tracked files. For untracked files it excludes this path locally in the containing Git repository. Credentials stay outside the project.</>;
}

async function installCodex(base: string) {
  const status = await post<CodexStatus>(base + '/codex/install');
  if (!status.configured && !status.tracked) throw new Error(status.message || 'Check the folder permissions and try again.');
}

function Permissions({project}: {project?: Project}) {
  const [write, setWrite] = useState(project?.writable ?? false);
  return <>
    <label className="checkbox-field"><input type="checkbox" name="writable" checked={write} onChange={e => setWrite(e.target.checked)}/>
      Let Codex save proposals</label>
    <label className="checkbox-field"><input name="autoContinue" type="checkbox" disabled={!write} defaultChecked={project?.autoContinue}/>
      Ask Codex once about edits missing a checkpoint. This can use extra tokens.</label>
    <small>ATLAS keeps hook metadata locally. Codex may share retrieved lessons with your model provider. Keep secrets out of checkpoints.</small>
  </>;
}
const permissions = (form: FormData) => ({
  writable: form.has('writable'), autoContinue: form.has('writable') && form.has('autoContinue'),
});

function RepositoryFolder({busy, required, pick}: {
  busy: boolean; required?: boolean; pick?: (setPath: (value: string) => void) => Promise<void>;
}) {
  const [path, setPath] = useState('');
  return <div className="folder-field">
    <label htmlFor="expertise-folder">Local path to trusted expertise repository</label>
    <div>
      <input id="expertise-folder" name="clonePath" required={required} maxLength={4096} value={path} title={path}
        onChange={e => setPath(e.target.value)} autoComplete="off" spellCheck={false}
        placeholder="Full path to an ATLAS expertise repository"/>
      {pick && <button type="button" className="button secondary" disabled={busy}
        aria-label="Browse for expertise repository" onClick={() => void pick(setPath)}><FolderOpen size={16}/>Browse…</button>}
    </div>
  </div>;
}

function folderPicker(desktop: Desktop | undefined, busy: boolean, setBusy: (busy: boolean) => void, setError: (error: string) => void) {
  if (!desktop) return;
  return async (setPath: (value: string) => void) => {
    if (busy) return;
    setBusy(true);
    setError('');
    try {
      const path = await desktop.call('chooseFolder');
      if (path) setPath(path);
    } catch {
      setError('Could not open the folder picker. Enter the full folder path instead.');
    } finally {
      setBusy(false);
    }
  };
}

function ProjectFields({desktop, busy, setBusy, setError}: {
  desktop?: Desktop;
  busy: boolean; setBusy: (busy: boolean) => void; setError: (error: string) => void;
}) {
  const [root, setRoot] = useState('');
  const [name, setName] = useState<string>();
  const pick = folderPicker(desktop, busy, setBusy, setError);
  const suggestedName = root.split(/[\\/]/).filter(Boolean).at(-1)?.trim().slice(0, 100) ?? '';
  return <>
    <FolderOpen size={34}/>
    <div><h1>Connect a project</h1>
      <p>Choose a local folder. ATLAS keeps expertise history separately.</p></div>
    <div className="folder-field">
      <label htmlFor="project-root">Project folder</label>
      <div>
        <input id="project-root" name="root" required maxLength={4096} value={root} title={root}
          onChange={e => setRoot(e.target.value)} autoComplete="off" spellCheck={false}
          placeholder={pick ? 'Choose a folder or enter its full path' : 'Enter the full path to your project folder'}/>
        {pick && <button type="button" className="button secondary" disabled={busy}
          aria-label="Browse for project folder" onClick={() => void pick(setRoot)}><FolderOpen size={16}/>Browse…</button>}
      </div>
    </div>
    <label>Project name<input name="name" maxLength={100} required placeholder="Inventory dashboard" autoComplete="off"
      value={name ?? suggestedName} onChange={e => setName(e.target.value)}
      onBlur={() => { if (!name?.trim()) setName(undefined); }}/></label>
    <details>
      <summary>Start from an existing expertise repository</summary>
      <RepositoryFolder {...{busy, pick}}/>
      <small>Leave blank to start fresh. Verify imported lessons against this project before using them.</small>
    </details>
  </>;
}

export default function Projects({desktop, loaded, back}: {desktop?: Desktop; loaded: () => void; back: () => void}) {
  const [projects, setProjects] = useState<Project[]>([]);
  const [agentUrl, setAgentUrl] = useState('');
  const [selected, setSelected] = useState('');
  const [token, setToken] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState<Tab>('Explorer');
  const project = projects.find(p => p.id === selected);
  useEffect(() => {
    const ctl = new AbortController();
    void request<{projects: Project[]; agentUrl: string; error?: string}>('/projects', {signal: ctl.signal}).then(data => {
      if (ctl.signal.aborted) return;
      if (data.error) setError(data.error);
      setProjects(data.projects); setSelected(data.projects[0]?.id ?? ''); setAgentUrl(data.agentUrl);
    }).catch(e => {if (!ctl.signal.aborted) setError(errorMessage(e));}).finally(() => {
      if (!ctl.signal.aborted) {setLoading(false); loaded();}
    });
    return () => ctl.abort();
  }, [loaded]);
  function select(id: string) {
    setError(''); setSelected(id); setTab('Explorer');
  }
  function update(next: Project) {
    setProjects(old => old.some(p => p.id === next.id) ? old.map(p => p.id === next.id ? next : p) : [...old, next]);
  }
  function connect(setup: ProjectSetup, automatic = false) {
    update(setup.project); select(setup.project.id); setAgentUrl(setup.agentUrl);
    setToken(automatic ? '' : setup.token); setTab('Codex Desktop');
  }
  function remove() {
    const remaining = projects.filter(p => p.id !== selected);
    setProjects(remaining); select(remaining[0]?.id ?? '');
  }

  return <div className="library-shell projects">
    <header className="mast">
      <div className="sp-brand"><BookOpen size={24}/> Legacy library</div>
      <div id="lookup"/>
      <div id="access"/>
      {desktop && <DesktopControls desktop={desktop}/>}
    </header>
    <aside className="sp-rail">
      <button className="button secondary" disabled={busy} onClick={back}><FolderOpen size={15}/>Back to folders</button>
      <button className="button secondary" disabled={busy || loading} onClick={() => select('')}><Plus size={15}/>Add project</button>
      <nav aria-label="Projects">
        {projects.map(p => <button key={p.id} aria-current={selected === p.id || undefined} title={p.root}
          disabled={busy} onClick={() => {if (selected !== p.id) select(p.id);}}>
          <FolderOpen size={16}/><span>{p.name}</span>{p.paused && <CirclePause size={14} aria-label="Paused"/>}
        </button>)}
      </nav>
      <div id="views"/>
      <div id="directory"/>
      <div className="sp-links">
        <div id="settings"/>

        <select aria-label="Appearance" defaultValue={readTheme()} onChange={e => applyTheme(e.target.value as ThemeMode)}>
          <option value="system">System theme</option><option value="dark">Dark theme</option><option value="light">Light theme</option>
        </select>
      </div>
    </aside>
    <main className="sp-main">
      <div className="sp-scroll" key={selected}>
        {!project && error && <p className="inline-error" role="alert">{error}</p>}
        {loading ? <p className="sp-page" role="status">Loading projects…</p> : !project ?
          <form className="sp-page form-fields connect-form" onSubmit={async event => {
            event.preventDefault();
            if (busy) return;
            setBusy(true); setError('');
            const data = new FormData(event.currentTarget);
            try {
              const setup = await post<ProjectSetup>('/projects', {name: data.get('name'), root: data.get('root'),
                clonePath: data.get('clonePath') || undefined, ...permissions(data)});
              const automatic = data.has('setupCodex');
              let failure = '';
              if (automatic) {
                try {await installCodex('/projects/' + setup.project.id);}
                catch (e) {failure = 'Project added. Codex setup failed. ' + errorMessage(e);}
              }
              connect(setup, automatic);
              setError(failure);
            } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
          }}>
            <ProjectFields desktop={desktop} busy={busy} setBusy={setBusy} setError={setError}/>
            <h2>Codex access</h2>
            <div>
              <label className="checkbox-field"><input name="setupCodex" type="checkbox" defaultChecked disabled={busy}
                aria-describedby="setup-scope"/>Set up Codex Desktop</label>
              <small id="setup-scope"><SetupScope/></small>
            </div>
            <Permissions/>
            <div className="sp-actions"><button className="button primary" disabled={busy}>Connect project</button>
              {projects.length > 0 && <button type="button" className="button secondary" disabled={busy}
                onClick={() => select(projects[0].id)}>Cancel</button>}</div>
          </form> :
          <Workspace legacy key={project.id} initialError={error} {...{desktop, project, tab, setTab, connect, remove, update, agentUrl}}/>}
      </div>
    </main>
    {token && <Modal title="Save your project token now" onClose={() => {if (window.confirm('Close the token without confirming you saved it?')) setToken('');}}>
      <div className="form-fields">
        <p>This token grants access to {project?.name}. Store it in a secret manager. You can replace it later, but you cannot reveal it again.</p>
        <label>ATLAS_PROJECT_TOKEN<input data-autofocus type="password" readOnly autoComplete="off" value={token} onFocus={e => e.target.select()}/></label>
        <div className="sp-actions"><CopyButton text={token} label="Copy token"/>
          <button className="button primary" onClick={() => setToken('')}>I’ve saved the token</button></div>
      </div>
    </Modal>}
  </div>;
}

type ConnectionList = {projects: Project[]; agentUrl: string; error?: string};

export function AgentTools({folder, desktop, worktree}: {
  folder: Folder; desktop?: Desktop; worktree: (setup: ProjectSetup) => void;
}) {
  const [revision, reload] = useState(0);
  const {data, error} = useQuery<ConnectionList>('/projects', undefined, revision);
  const [updated, update] = useState<Project>();
  const [agentUrl, setAgentUrl] = useState<string>();
  const [token, setToken] = useState('');
  const [tab, setTab] = useState<Tab>('Explorer');
  const [initialError, setError] = useState('');
  const matches = (root: string) => root === folder.root ||
    (/^[a-z]:/i.test(root) && root.toLowerCase() === folder.root.toLowerCase());
  const project = updated ?? data?.projects.find(p => matches(p.root));
  const problem = data?.error || error;
  function connect(setup: ProjectSetup, automatic = false, failure = '') {
    if (!matches(setup.project.root)) {
      worktree(setup);
      return;
    }
    update(setup.project);
    setAgentUrl(setup.agentUrl);
    setToken(automatic ? '' : setup.token);
    setError(failure);
    setTab('Codex Desktop');
  }
  if (problem) return <main className="empty-knowledge">
    <p role="alert">{problem}</p><button className="button secondary" onClick={() => reload(n => n+1)}>Retry</button>
  </main>;
  if (!data) return <p role="status" className="sp-page">Checking agent access…</p>;
  if (!project) return <main className="timeline-scroll">
    <div className="folder-history paper">
      <h1>Agent tools</h1>
      <p>Connect this folder to use MCP, Codex, the specialist graph and checkpoint comparisons.
        Your records stay in <code>.atlas</code>. Access settings stay on this device.</p>
      <Connect root={folder.root} {...{desktop, connect}}/>
    </div>
  </main>;

  return <div className="library-shell projects">
    <header className="mast">
      <div id="lookup"/>
      <div id="access"/>
    </header>
    <aside className="sp-rail">
      <div id="views"/>
      <div id="directory"/>
      <div className="sp-links" id="settings"/>
    </aside>
    <main className="sp-main">
      <Workspace key={project.id} {...{desktop, project, tab, setTab, connect, update, initialError}} agentUrl={agentUrl ?? data.agentUrl}
        remove={() => {update(undefined); reload(n => n + 1); setError('');}}/>
    </main>
    {token && <Token name={project.name} token={token} close={() => setToken('')}/>}
  </div>;
}

export function Connect({desktop, root, clone = false, connect}: {
  desktop?: Desktop; root: string; clone?: boolean;
  connect: (setup: ProjectSetup, automatic: boolean, failure: string) => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const pick = folderPicker(desktop, busy, setBusy, setError);
  return <form className="form-fields connect-form" onSubmit={async event => {
    event.preventDefault();
    if (busy) return;
    setBusy(true); setError('');
    const data = new FormData(event.currentTarget);
    try {
      const setup = await post<ProjectSetup>('/projects', {name: data.get('name'), root, ...permissions(data),
        clonePath: clone ? data.get('clonePath') : undefined});
      const automatic = data.has('setupCodex');
      let failure = '';
      if (automatic) {
        try {await installCodex('/projects/' + setup.project.id);}
        catch (e) {failure = 'Project added. Codex setup failed. ' + errorMessage(e);}
      }
      connect(setup, automatic, failure);
    } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }}>
    <code className="sp-original">{root}</code>
    <label>Project name<input name="name" maxLength={100} required autoComplete="off"
      defaultValue={root.split(/[\\/]/).filter(Boolean).at(-1)?.trim().slice(0, 100)}/></label>
    {clone && <>
      <RepositoryFolder required {...{busy, pick}}/>
      <small>Choose an empty destination and verify the source before importing its lessons.</small>
    </>}
    <h2>Codex access</h2>
    <div>
      <label className="checkbox-field"><input name="setupCodex" type="checkbox" defaultChecked disabled={busy}
        aria-describedby="setup-scope"/>Set up Codex Desktop</label>
      <small id="setup-scope"><SetupScope/></small>
    </div>
    <Permissions/>
    {error && <p role="alert">{error}</p>}
    <div><button className="button primary" disabled={busy}>Connect project</button></div>
  </form>;
}

export function Token({name, token, close}: {name: string; token: string; close: () => void}) {
  return <Modal title="Save your project token now" onClose={() => {if (window.confirm('Close the token without confirming you saved it?')) close();}}>
    <div className="form-fields">
      <p>This token grants access to {name}. Store it in a secret manager. You can replace it later, but you cannot reveal it again.</p>
      <label>ATLAS_PROJECT_TOKEN<input data-autofocus type="password" readOnly autoComplete="off" value={token} onFocus={e => e.target.select()}/></label>
      <div className="sp-actions"><CopyButton text={token} label="Copy token"/>
        <button className="button primary" onClick={close}>I’ve saved the token</button></div>
    </div>
  </Modal>;
}

function Workspace({desktop, project, update, remove, connect, tab, setTab, agentUrl, initialError, legacy = false}: {
  legacy?: boolean;
  desktop?: Desktop;
  project: Project; update: (p: Project) => void; remove: () => void; connect: (s: ProjectSetup) => void;
  tab: Tab; setTab: (name: Tab) => void; agentUrl: string; initialError: string;
}) {
  const [mounted, setMounted] = useState(false);
  useEffect(() => setMounted(true), []);
  const base = '/projects/' + project.id;
  const [revision, setRevision] = useState(0);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState<Confirm>();
  const [error, setError] = useState(initialError);
  const [notice, setNotice] = useState('');
  const [preview, setPreview] = useState('');
  const {data, error: loadError} = useQuery<Overview>(base + '/open', {pin: preview || project.pin || 'latest', limit: 50}, revision);
  const refresh = () => setRevision(v => v + 1);
  function navigate(name: Tab) {
    setTab(name); if (name === 'Codex Desktop' || name === 'Project settings') refresh(); setError(''); setNotice('');
  }
  async function run(action: () => Promise<void>) {
    setBusy(true); setError(''); setNotice('');
    try {await action();} catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }
  async function options(patch: Partial<Options>) {
    const {branch, pin, writable, autoContinue} = project;
    update(await post<Project>(base + '/options', {branch, pin, writable, autoContinue, ...patch}));
    setPreview(''); refresh(); setNotice('Project settings saved.');
  }
  if (!mounted) return null;
  const confirmLabels = {
    rotate: ['Replace project token?', 'This immediately revokes the old manual token. Update any clients using that token after saving its replacement.', 'Replace token'],
    delete: ['Delete project?', 'This revokes access and removes unmodified ATLAS entries from untracked Codex settings. The folder and its .atlas records stay in place.', 'Delete project data']
  };
  return <div className="sp-page project-workspace">
    {createPortal(<div className="project-title">
      <h1 title={project.root}>{project.name}</h1>
      <small title={project.root}><GitBranch size={13}/> {project.branch}
        {project.pin && ' · pinned'}</small>
    </div>, document.getElementById('views')!)}
    {createPortal(<div className="sp-actions">
        <small className="permission">{project.paused ? 'Paused' : project.writable && !project.pin ? 'Codex can contribute' : 'Codex read only'}</small>
        <button className="button secondary" disabled={busy} onClick={() => {setError(''); setNotice(''); refresh();}}><RefreshCw size={14}/>Reload</button>
        <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
          update(await post<Project>(base + '/pause', {paused: !project.paused})); refresh();
        })}>{project.paused ? <><Play size={14}/>Resume access</> : <><Pause size={14}/>Pause access</>}</button>
      </div>
    , document.getElementById('access')!)}
    {['views','settings'].map((target,i) => createPortal(
      <nav aria-label={i ? 'Configuration' : 'Project views'}>{tabs.slice(i ? 4 : 0, i ? undefined : 4).map(([name, Icon]) =>
        <button key={name} disabled={busy} aria-current={tab === name ? 'page' : undefined} onClick={() => navigate(name)}>
          <Icon size={17}/>{!legacy && name === 'Timeline' ? 'Checkpoints' : name}</button>)}</nav>, document.getElementById(target)!, target))}
    {data && !preview && !project.pin && <Compact base={base} name={project.name} head={data.head} refresh={() => {refresh(); setTab('Timeline');}}/>}
    {!legacy && <p className="agent-context">{project.name} · {project.branch} · {project.pin || preview ?
      'Historical checkpoint' : project.repositoryId ? 'Worktree linked to ' + (data?.repositoryPath || 'another folder') :
        project.branch === 'main' ? 'Agent checkpoints for this folder' : 'Separate checkpoint branch'}</p>}
    {project.paused && <p className="sp-note">Agent access is paused. You can still inspect the repository here.</p>}
    {notice && <p role="status">{notice}</p>}
    {(error || loadError) && <p role="alert">{error || loadError}</p>}
    {tab === 'Codex Desktop' && <Connection {...{base, revision, busy}} url={agentUrl} overview={data}
      rotate={() => setConfirming('rotate')} configure={install => void run(async () => {
        if (install) await installCodex(base);
        else await post(base + '/codex/remove');
        refresh();
      })}/>}
    {tab === 'Project settings' && <>
      <form className="form-fields connect-form" key={project.grantVersion} onSubmit={event => {
        event.preventDefault();
        const settings = permissions(new FormData(event.currentTarget));
        void run(() => options(settings));
      }}>
        <h2>Codex permissions</h2>
        {project.pin && <p>While pinned, Codex can only read historical knowledge.</p>}
        <Permissions project={project}/>
        <div><button className="button primary" disabled={busy}>Save permissions</button></div>
      </form>
      <Attachments {...{desktop, base, revision, busy, refresh}}/>
      {legacy && <PortableLessons key={project.id} base={base} root={project.root}/>}
      <section>
        <h2>Expertise repository</h2><p><code>{project.root}</code></p>
        {data?.repositoryPath && <>
          <p>Review the files and Git history before sharing. Agent checkpoints use their own Git references.
            Commit changes under <code>.atlas</code> to record them on the folder timeline.</p>
          <label>Repository path<input readOnly value={data.repositoryPath} onFocus={e => e.currentTarget.select()}/></label>
          <label>Local branch head<input readOnly value={data.branches[data.branch]} onFocus={e => e.currentTarget.select()}/></label>
          {project.pin && <p>Codex is pinned to <code>{project.pin}</code>.</p>}
        </>}
        <div className="sp-actions">
          <button className="sp-chip danger" disabled={busy} onClick={() => setConfirming('delete')}>Delete project</button>
        </div>
      </section>
    </>}
    {(tab !== 'Codex Desktop' && tab !== 'Project settings') && (data ? <>
      {preview ? <div className="sp-actions branch-bar"><strong>Inspecting {short(preview)}</strong><small>Read only · Codex binding unchanged</small>
        <button className="sp-chip" onClick={() => setPreview('')}>Return to current</button>
        <button className="sp-chip" disabled={busy} onClick={() => void run(() => options({pin: preview}))}>Pin for Codex</button></div> :
        project.pin ? <div className="sp-actions branch-bar"><strong>Codex pinned to {short(project.pin)}</strong>
          <button className="sp-chip" disabled={busy} onClick={() => void run(() => options({pin: null}))}>Unpin and return to branch</button></div> : null}
      <Studio key={data.head} {...{base, data, refresh, tab, setTab}} root={project.root} locked={!!preview || !!project.pin}
        inspect={id => {setPreview(id); setTab('Explorer');}} setup={() => navigate('Codex Desktop')}/>
      <Branches {...{base, data, connect, refresh}} locked={!!preview || !!project.pin} switchTo={branch => options({branch, pin: null})}/>
    </> : !loadError && <p role="status">Loading expertise…</p>)}
    {confirming && <Modal title={confirmLabels[confirming][0]} onClose={() => {if (!busy) setConfirming(undefined);}}>
      <div className="form-fields">
        <p>{confirmLabels[confirming][1]}</p>
        <div className="sp-actions">
          <button data-autofocus className="button secondary" disabled={busy} onClick={() => setConfirming(undefined)}>Cancel</button>
          <button className="button primary" disabled={busy} onClick={() => void run(async () => {
            setConfirming(undefined);
            if (confirming === 'rotate') connect(await post<ProjectSetup>(base + '/rotate'));
            else {
              await post(base + '/' + confirming);
              if (confirming === 'delete') remove();
            }
          })}>{confirmLabels[confirming][2]}</button>
        </div>
      </div>
    </Modal>}
  </div>;
}

type Attachment = {alias: string; pin: string};
type AttachmentAction = {mode: 'attach'} | {mode: 'replace' | 'detach'; current: Attachment};

function Attachments({desktop, base, revision, busy, refresh}: {
  desktop?: Desktop;
  base: string; revision: number; busy: boolean; refresh: () => void;
}) {
  const path = base + '/attachments';
  const {data, error} = useQuery<Attachment[]>(path, undefined, revision);
  const [action, setAction] = useState<AttachmentAction>();
  return <section aria-label="Read-only attachments">
    <div className="sp-actions section-heading">
      <h2>Read-only attachments</h2>
      <button className="button secondary" disabled={busy || !data} onClick={() => setAction({mode: 'attach'})}>
        <Plus size={15}/>Attach expertise</button>
    </div>
    <p>Agents can consult these exact checkpoints alongside local expertise. Attachments stay on this device. Use Specialists to share a pinned dependency with the folder.</p>
    {error && <span role="alert">{error} Use Reload to check again.</span>}
    {!data && !error && <span role="status">Loading attachments…</span>}
    {data?.length === 0 && <small>No attachments yet.</small>}
    {data?.map(current => <article key={current.alias} className="sp-actions section-heading">
      <div><strong>{current.alias}</strong><br/><code>{current.pin}</code></div>
      <div className="sp-actions">
        <button className="sp-chip" disabled={busy} aria-label={'Replace ' + current.alias}
          onClick={() => setAction({mode: 'replace', current})}>Replace</button>
        <button className="sp-chip danger" disabled={busy} aria-label={'Detach ' + current.alias}
          onClick={() => setAction({mode: 'detach', current})}>Detach</button>
      </div>
    </article>)}
    {action && <AttachmentDialog {...{desktop, path, action}} onClose={() => setAction(undefined)}
      onSaved={() => {setAction(undefined); refresh();}}/>}
  </section>;
}

function AttachmentDialog({desktop, path, action, onClose, onSaved}: {
  desktop?: Desktop;
  path: string; action: AttachmentAction; onClose: () => void; onSaved: () => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const pick = folderPicker(desktop, busy, setBusy, setError);
  const current = action.mode === 'attach' ? undefined : action.current;
  const detach = action.mode === 'detach';
  const label = detach ? 'Detach expertise' : current ? 'Replace attachment' : 'Attach expertise';
  return <Modal title={label} onClose={() => {if (!busy) onClose();}}>
    <form className="form-fields" onSubmit={async event => {
      event.preventDefault();
      if (busy) return;
      const form = new FormData(event.currentTarget);
      setBusy(true); setError('');
      try {
        // Use the pin the owner reviewed when opening the dialog, even if the list changes.
        if (action.mode === 'detach')
          await post(path + '/remove', {alias: action.current.alias, expectedPin: action.current.pin});
        else await post(path, {alias: current?.alias ?? form.get('alias'), clonePath: form.get('clonePath'),
          pin: form.get('pin'), expectedPin: current?.pin});
        onSaved();
      } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
    }}>
      {current && <div className="sp-original"><strong>{current.alias}</strong><br/><code>{current.pin}</code></div>}
      {detach ? <p>Agents will lose access to this copy. The original repository and any evidence already shared stay unchanged.</p> : <>
        <p>Review the entire checkpoint first. Agents with project access can share its lessons and history with a model provider.</p>
        {!current && <div>
          <label>Alias<input data-autofocus required name="alias" maxLength={40} autoComplete="off"
            spellCheck={false} placeholder="frame" aria-describedby="alias-help"/></label>
          <small id="alias-help">Start with a lowercase letter. Use lowercase letters, digits, hyphens or underscores. ATLAS reserves “local”.</small>
        </div>}
        <RepositoryFolder required {...{busy, pick}}/>
        <label>Expertise checkpoint<input name="pin" required pattern="[0-9a-f]{40}" autoComplete="off" spellCheck={false}
          title="Enter the full 40-character lowercase commit ID" placeholder="Full 40-character lowercase commit ID"/></label>
        <small>For another ATLAS project, copy its repository path and local branch head from Project settings.</small>
      </>}
      {error && <span role="alert">{error}</span>}
      <div className="sp-actions">
        <button type="button" data-autofocus={detach || undefined} className="button secondary" disabled={busy} onClick={onClose}>Cancel</button>
        <button className="button primary" disabled={busy}>{label}</button>
      </div>
    </form>
  </Modal>;
}

function CopyButton({text, label}: {text: string; label: string}) {
  const [status, setStatus] = useState('');
  return <button className="button secondary" onClick={async () => {
    try { await navigator.clipboard.writeText(text); setStatus('Copied'); }
    catch { setStatus('Select and copy manually'); }
  }}>
    {status === 'Copied' ? <Check size={14}/> : <Copy size={14}/>}{status || label}
  </button>;
}

const testPrompt = 'Call atlas_context with this thread’s ATLAS handle and tell me whether you found any prior project decisions.';

function Connection({base, revision, busy, url, overview, rotate, configure}: {
  base: string; revision: number; busy: boolean; url: string; overview?: Overview;
  rotate: () => void; configure: (install: boolean) => void;
}) {
  const h = overview?.health;
  const {data, error} = useQuery<CodexStatus>(base + '/codex', undefined, revision);
  const config = data?.manualConfig;
  return <div className="connection">
    {!data && !error && <p role="status">Checking Codex settings…</p>}
    {error && <p role="alert">Could not check Codex settings. {error} Use Reload to check again.</p>}
    {data && <section>
      <h2>{data.tracked ? 'Git tracks this configuration' : data.configured ? 'MCP and hooks installed' : data.managed ? 'Codex setup needs attention' : 'Set up Codex Desktop'}</h2>
      {data.message && <p>{data.message}</p>}
      {data.tracked ? <p>Automatic setup is skipped. You can still use ATLAS here or connect a separate MCP client. Disconnecting leaves the tracked file in place.</p> : data.configured ? <>
        <ol>
          <li>Keep ATLAS running. Open this exact folder in Codex Desktop and confirm that you trust it.</li>
          <li>Review the ATLAS hooks in Codex and approve them if they look right. Start a fresh local thread and try the prompt below.</li>
          <li>Click <strong>Reload</strong> here. A new <strong>Hook received</strong> time confirms a hook ran.
            A new <strong>Brief requested</strong> time confirms Codex fetched context with its handle.</li>
        </ol>
        <div className="test-prompt"><p>{testPrompt}</p><CopyButton text={testPrompt} label="Copy test prompt"/></div>
        <small>Keep the machine-specific entries in <code>.codex/config.toml</code> local. If you move ATLAS, reapply setup and review the hooks again.</small>
      </> : <p><SetupScope/></p>}
      <div className="sp-actions">
        {!data.tracked && <button className={data.configured ? 'button secondary' : 'button primary'} disabled={busy}
          onClick={() => configure(true)}>{data.configured || data.managed ? 'Reapply setup' : 'Set up Codex Desktop'}</button>}
        {data.managed && <button className="sp-chip" disabled={busy} onClick={() => configure(false)}>{data.tracked ? 'Disconnect ATLAS' : 'Remove ATLAS entries'}</button>}
      </div>
    </section>}
    <section>
      <h2>Connection activity</h2>
      <small>Activity reflects the last observed events. Review the checkpoint history to see what Codex saved.</small>
      {h && <dl className="health">
        {Object.entries({'Hook received': time(h.lastEvent), 'Hint issued': time(h.lastHint), 'Brief requested': time(h.lastOpen),
          'Checkpoint': time(h.lastCheckpoint), 'Pending': h.pending, 'Replayed': h.replayed}).map(([item, value]) =>
          <div key={item}><dt>{item}</dt><dd>{value}</dd></div>)}
      </dl>}
    </section>
    <section>
      <details>
        <summary>Manual setup and project token</summary>
        <p>If you need a token for a manual connection, replace it here. Save the new token privately and update any clients that use it.</p>
        <button className="sp-chip" disabled={busy} onClick={rotate}>Replace project token</button>
        {config && <>
          <ol>
            <li>Keep ATLAS running. Set <code>ATLAS_PROJECT_TOKEN</code> and <code>ATLAS_AGENT_URL</code> (<code>{url}</code>) in a local environment for this trusted folder only.</li>
            <li>Keep the full headless executable path. Merge these entries into the project’s <code>.codex/config.toml</code>. Preserve existing settings and avoid duplicate hooks.</li>
            <li>Restart Codex Desktop, review the hooks and open a fresh thread in this folder.</li>
          </ol>
          <CopyButton text={config} label="Copy configuration"/>
          <pre>{config}</pre>
        </>}
      </details>
    </section>
  </div>;
}
