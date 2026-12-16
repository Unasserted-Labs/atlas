import { useEffect, useState } from 'react';
import { BookOpen, Check, CirclePause, Copy, FolderGit2, GitBranch, History, Library, Monitor, Pause, Play, Plus, RefreshCw, Settings2, Waypoints } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { AtlasMark, Modal } from './Dialogs';
import { applyTheme, readTheme, type ThemeMode } from './theme';
import ProjectTree from './ProjectTree';
import { short, time, useQuery, type Project, type ProjectSetup, type Overview, type Options } from './projectApi';
import { Knowledge, Branches, HistoryPanel } from './Knowledge';

interface Props { research: () => void }
const tabs = [['Knowledge', Waypoints], ['History', History], ['Journal', BookOpen], ['Codex Desktop', Monitor], ['Project settings', Settings2]] as const;
type Tab = typeof tabs[number][0];
type Confirm = 'rotate' | 'clear-journal' | 'delete';

function Permissions({project}: {project?: Project}) {
  const [write, setWrite] = useState(project?.writable ?? false);
  return <>
    <label className="checkbox-field"><input type="checkbox" name="writable" checked={write} onChange={e => setWrite(e.target.checked)}/>
      Let Codex save knowledge checkpoints</label>
    <label className="checkbox-field"><input name="autoContinue" type="checkbox" disabled={!write} defaultChecked={project?.autoContinue}/>
      Ask Codex once about edits missing a checkpoint. This can use extra tokens.</label>
    <label className="checkbox-field"><input type="checkbox" name="captureText" defaultChecked={project?.captureText}/>
      Allow ATLAS to save prompts and final answers in the local journal</label>
    <small>Hooks can store session metadata and edited paths. Agents can send retrieved material to their model provider. Keep secrets out of checkpoints and captured chats.</small>
  </>;
}
const permissions = (form: FormData) => ({
  writable: form.has('writable'), autoContinue: form.has('writable') && form.has('autoContinue'), captureText: form.has('captureText')
});

export default function ProjectTimeline({research}: Props) {
  const [projects, setProjects] = useState<Project[]>([]);
  const [agentUrl, setAgentUrl] = useState('');
  const [selected, setSelected] = useState('');
  const [token, setToken] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [tab, setTab] = useState<Tab>('Knowledge');
  const project = projects.find(p => p.id === selected);
  useEffect(() => {
    const ctl = new AbortController();
    void request<{projects: Project[]; agentUrl: string}>('/projects', {signal: ctl.signal}).then(data => {
      if (ctl.signal.aborted) return;
      setProjects(data.projects); setSelected(data.projects[0]?.id ?? ''); setAgentUrl(data.agentUrl);
    }).catch(e => {if (!ctl.signal.aborted) setError(errorMessage(e));}).finally(() => {if (!ctl.signal.aborted) setLoading(false);});
    return () => ctl.abort();
  }, []);
  function select(id: string) {
    setError(''); setSelected(id); setTab('Knowledge');
  }
  function update(next: Project) {
    setProjects(old => old.some(p => p.id === next.id) ? old.map(p => p.id === next.id ? next : p) : [...old, next]);
  }
  function connect(setup: ProjectSetup) {
    update(setup.project); select(setup.project.id); setAgentUrl(setup.agentUrl); setToken(setup.token); setTab('Codex Desktop');
  }
  function remove() {
    const remaining = projects.filter(p => p.id !== selected);
    setProjects(remaining); select(remaining[0]?.id ?? '');
  }

  return <div className="library-shell projects">
    <aside className="sp-rail">
      <div className="sp-brand"><AtlasMark/> ATLAS</div>
      <button className="button secondary" disabled={busy || loading} onClick={() => select('')}><Plus size={15}/>Add project</button>
      <nav aria-label="Repositories">
        <h2 className="kicker">Projects</h2>
        {projects.map(p => <button key={p.id} aria-current={selected === p.id || undefined} title={p.root}
          disabled={busy} onClick={() => {if (selected !== p.id) select(p.id);}}>
          <FolderGit2 size={16}/><span>{p.name}</span>{p.paused && <CirclePause size={14} aria-label="Paused"/>}
        </button>)}
      </nav>
      <div className="sp-links">
        <button onClick={research} disabled={busy}><Library size={16}/>Research library</button>
        <select aria-label="Appearance" defaultValue={readTheme()} onChange={e => applyTheme(e.target.value as ThemeMode)}>
          <option value="system">System theme</option><option value="dark">Dark theme</option><option value="light">Light theme</option>
        </select>
      </div>
    </aside>
    <main className="sp-main">
      <div className="sp-scroll" key={selected}>
        {error && <p className="inline-error" role="alert">{error}</p>}
        {loading ? <p className="sp-page" role="status">Loading projects…</p> : !project ?
          <form className="sp-page form-fields connect-form" onSubmit={async event => {
            event.preventDefault(); setBusy(true); setError('');
            const data = new FormData(event.currentTarget);
            try {
              connect(await post<ProjectSetup>('/projects', {name: data.get('name'), root: data.get('root'), ...permissions(data)}));
            } catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
          }}>
            <FolderGit2 size={34}/>
            <div><h1>Connect a repository</h1>
              <p>Keep decisions, experiments and open questions available across Codex Desktop sessions. Each checkpoint links back to your checkout.</p></div>
            <label>Project name<input name="name" maxLength={100} required placeholder="Simulation editor" autoComplete="off"/></label>
            <label>Absolute path to Git root<input name="root" maxLength={4096} required placeholder="/home/me/code/editor" autoComplete="off" spellCheck={false}/></label>
            <h2>Access for this checkout</h2>
            <Permissions/>
            <div className="sp-actions"><button className="button primary" disabled={busy}>Connect project</button>
              {projects.length > 0 && <button type="button" className="button secondary" disabled={busy}
                onClick={() => select(projects[0].id)}>Cancel</button>}</div>
          </form> :
          <Workspace {...{project, tab, setTab, connect, remove, update, agentUrl}}/>}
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

function Workspace({project, update, remove, connect, tab, setTab, agentUrl}: {
  project: Project; update: (p: Project) => void; remove: () => void; connect: (s: ProjectSetup) => void;
  tab: Tab; setTab: (name: Tab) => void; agentUrl: string;
}) {
  const base = '/projects/' + project.id;
  const [revision, setRevision] = useState(0);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState<Confirm>();
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [preview, setPreview] = useState('');
  const {data, error: loadError} = useQuery<Overview>(base + '/open', {pin: preview || project.pin || 'latest'}, revision);
  const refresh = () => setRevision(v => v + 1);
  function navigate(name: Tab) {
    setTab(name); setPreview(''); refresh(); setError(''); setNotice('');
  }
  async function run(action: () => Promise<void>) {
    setBusy(true); setError(''); setNotice('');
    try {await action();} catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }
  async function options(patch: Partial<Options>) {
    const {branch, pin, writable, autoContinue, captureText} = project;
    update(await post<Project>(base + '/options', {branch, pin, writable, autoContinue, captureText, ...patch}));
    setPreview(''); refresh(); setNotice('Project settings saved.');
  }
  const confirmLabels = {
    rotate: ['Replace project token?', 'This immediately revokes the old token. Update the environment for Codex Desktop after saving its replacement.', 'Replace token'],
    'clear-journal': ['Clear private journal?', 'Remove captured turns, group labels and journal links. Checkpoints and any excerpts saved in them remain available.', 'Clear journal'],
    delete: ['Delete project?', 'Permanently remove this ATLAS binding, revoke its token and delete its journal. Removing the last binding may also delete project knowledge. Your Git checkout stays in place.', 'Delete project data']
  };
  return <div className="sp-page project-workspace">
    <header className="project-title">
      <div>
        <div className="kicker"><GitBranch size={14}/> {project.branch} {project.pin && ' · pinned'} · {project.paused ? 'Paused' : project.writable && !project.pin ? 'Agent writes on' : 'Agent read only'}</div>
        <h1>{project.name}</h1><code>{project.root}</code>
      </div>
      <div className="sp-actions">
        <button className="button secondary" disabled={busy} onClick={() => {setError(''); setNotice(''); refresh();}}><RefreshCw size={14}/>Reload</button>
        <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
          update(await post<Project>(base + '/pause', {paused: !project.paused})); refresh();
        })}>{project.paused ? <><Play size={14}/>Resume access</> : <><Pause size={14}/>Pause access</>}</button>
      </div>
    </header>
    <nav className="project-tabs" aria-label="Project views">{tabs.map(([name, Icon]) =>
      <button key={name} disabled={busy} aria-current={tab === name ? 'page' : undefined} onClick={() => navigate(name)}>
        <Icon size={15}/>{name}</button>)}</nav>
    {project.paused && <p className="sp-note">Agent access is paused. You can still inspect the repository here.</p>}
    {notice && <p role="status">{notice}</p>}
    {(error || loadError) && <p role="alert">{error || loadError}</p>}
    {tab === 'Journal' && <ProjectTree key={revision} projectId={project.id}/>}
    {tab === 'Codex Desktop' && <Connection root={project.root} url={agentUrl} overview={data} rotate={() => setConfirming('rotate')}/>}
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
      <section>
        <h2>Data management</h2>
        <div className="sp-actions">
          <button className="button secondary" onClick={() => setConfirming('clear-journal')}>Clear journal</button>
          <button className="sp-chip danger" onClick={() => setConfirming('delete')}>Delete project</button>
        </div>
      </section>
    </>}
    {(tab === 'Knowledge' || tab === 'History') && (data ? <>
      {preview ? <div className="sp-actions branch-bar"><strong>Inspecting {short(preview)}</strong><small>Read only · Codex binding unchanged</small>
        <button className="sp-chip" onClick={() => setPreview('')}>Return to current</button>
        <button className="sp-chip" disabled={busy} onClick={() => void run(() => options({pin: preview}))}>Pin for Codex</button></div> :
        project.pin ? <div className="sp-actions branch-bar"><strong>Codex pinned to {short(project.pin)}</strong>
          <button className="sp-chip" disabled={busy} onClick={() => void run(() => options({pin: null}))}>Unpin and return to branch</button></div> : null}
      <Branches {...{base, data, connect, refresh}} locked={!!preview || !!project.pin} switchTo={branch => options({branch, pin: null})}/>
      {tab === 'History' ? <HistoryPanel {...{base, data}} inspect={id => {setPreview(id); setTab('Knowledge');}}/> :
        <Knowledge key={data.head} {...{base, data, refresh}} locked={!!preview || !!project.pin} setup={() => navigate('Codex Desktop')}/>}
    </> : !loadError && <p role="status">Loading knowledge…</p>)}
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
              else {setNotice('Journal cleared.'); refresh();}
            }
          })}>{confirmLabels[confirming][2]}</button>
        </div>
      </div>
    </Modal>}
  </div>;
}

function CopyButton({text, label}: {text: string; label: string}) {
  const [status, setStatus] = useState('');
  return <button className="button secondary" onClick={() => void navigator.clipboard.writeText(text)
    .then(() => setStatus('Copied'), () => setStatus('Select and copy manually'))}>
    {status === 'Copied' ? <Check size={14}/> : <Copy size={14}/>}{status || label}
  </button>;
}

function Connection({root, url, overview, rotate}: {root: string; url: string; overview?: Overview; rotate: () => void}) {
  const h = overview?.health;
  const config = codexConfig(root);
  return <>
    <h2>Connection activity</h2>
    <small>Use Reload after opening a fresh thread. Timestamps show observed activity. Verify hook approvals separately in Codex Desktop.</small>
    {h && <dl className="health">
      {Object.entries({'Hook received': time(h.lastEvent), 'Hint issued': time(h.lastHint), 'Brief requested': time(h.lastOpen),
        'Checkpoint': time(h.lastCheckpoint), 'Pending': h.pending, 'Replayed': h.replayed}).map(([item, value]) =>
        <div key={item}><dt>{item}</dt><dd>{value}</dd></div>)}
    </dl>}
    <section>
      <h2>Connect Codex Desktop</h2>
      <ol>
        <li>Keep ATLAS running. Set <code>ATLAS_PROJECT_TOKEN</code> and <code>ATLAS_AGENT_URL</code> (<code>{url}</code>) in a local environment for this trusted checkout only. Keep tokens out of tracked files.</li>
        <li>With Atlas on your PATH, merge the entries below into the repository’s <code>.codex/config.toml</code>. Preserve existing settings. PostToolUse observes supported edits for checkpoint reminders.</li>
        <li>Restart Codex Desktop, review hooks in Settings and open a fresh thread here. Check for a hint and a brief request above.</li>
      </ol>
      <details className="sp-edit"><summary>Preview configuration</summary><pre>{config}</pre></details>
      <div className="sp-actions"><CopyButton text={config} label="Copy configuration"/>
        <button className="sp-chip" onClick={rotate}>Replace project token</button></div>
    </section>
  </>;
}

const codexConfig = (root: string) => '[mcp_servers.atlas_project]\ncwd = ' + JSON.stringify(root) + '\ncommand = "Atlas"\nargs = ["--project-mcp"]\nenv_vars = ["ATLAS_PROJECT_TOKEN", "ATLAS_AGENT_URL"]\n' +
  ['SessionStart', 'UserPromptSubmit', 'PostToolUse', 'Stop', 'Interrupt'].map(event =>
    '\n[[hooks.' + event + ']]\n' + (event === 'PostToolUse' ? 'matcher = "^apply_patch$"\n' : '') +
    '[[hooks.' + event + '.hooks]]\ntype = "command"\ncommand = "Atlas --codex-hook"\ntimeout = 3\n').join('');
