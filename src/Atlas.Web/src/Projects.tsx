import { useEffect, useState } from 'react';
import { Check, Copy, FolderOpen, Monitor, Pause, Play, RefreshCw, Settings2, Waypoints } from 'lucide-react';
import { errorMessage, post } from './api';
import { Modal } from './Dialogs';
import { time, useQuery, type Project, type ProjectSetup, type Overview } from './projectApi';
import { createPortal } from 'react-dom';
import { Studio } from './Studio';
import { Compact } from './Footprints';
import type { Folder } from './Folders';

const tabs = [['Explorer', FolderOpen], ['Graph', Waypoints], ['Codex Desktop', Monitor], ['Project settings', Settings2]] as const;
type Tab = typeof tabs[number][0];
type Confirm = 'rotate' | 'delete';
type CodexStatus = {configured: boolean; managed: boolean; tracked?: boolean; manualConfig?: string; message?: string};

function SetupScope() {
  return <>Codex setup adds MCP and hooks to this folder’s <code>.codex/config.toml</code>. ATLAS skips tracked files. For untracked files it excludes this path locally in the containing Git repository. Credentials stay outside the project.</>;
}

async function installCodex(base: string) {
  const status = await post<CodexStatus>(base + '/codex/install');
  if (!status.configured && !status.tracked) throw new Error(status.message || 'Check the folder permissions and try again.');
}

function Permissions({project}: {project?: Project}) {
  const [write, setWrite] = useState(project?.writable ?? false);
  return <>
    <label className="checkbox-field"><input type="checkbox" name="writable" checked={write} onChange={e => setWrite(e.target.checked)}/>
      Let connected agents save proposals</label>
    <label className="checkbox-field"><input name="autoContinue" type="checkbox" disabled={!write} defaultChecked={project?.autoContinue}/>
      Ask Codex once about edits without a proposal. This can use extra tokens.</label>
    <small>ATLAS keeps hook metadata locally. Agents may share retrieved lessons with your model provider. Keep secrets out of records.</small>
  </>;
}
const permissions = (form: FormData) => ({
  writable: form.has('writable'), autoContinue: form.has('writable') && form.has('autoContinue'),
});

type ConnectionList = {projects: Project[]; agentUrl: string; error?: string};

export function AgentTools({folder}: {folder: Folder}) {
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
      <p>Any assistant can read and edit the Markdown in <code>.atlas</code> without connecting.
        Connect for the specialist graph, MCP and optional Codex setup. Access settings stay on this device.</p>
      <Connect root={folder.root} connect={connect}/>
    </div>
  </main>;

  return <div className="projects">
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
      <Workspace key={project.id} {...{project, tab, setTab, connect, update, initialError}} agentUrl={agentUrl ?? data.agentUrl}
        remove={() => {update(undefined); reload(n => n + 1); setError('');}}/>
    </main>
    {token && <Token name={project.name} token={token} close={() => setToken('')}/>}
  </div>;
}

function Connect({root, connect}: {
  root: string;
  connect: (setup: ProjectSetup, automatic: boolean, failure: string) => void;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  return <form className="form-fields connect-form" onSubmit={async event => {
    event.preventDefault();
    if (busy) return;
    setBusy(true); setError('');
    const data = new FormData(event.currentTarget);
    try {
      const setup = await post<ProjectSetup>('/projects', {name: data.get('name'), root, ...permissions(data)});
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
    <h2>Agent access</h2>
    <div>
      <label className="checkbox-field"><input name="setupCodex" type="checkbox" disabled={busy}
        aria-describedby="setup-scope"/>Set up Codex Desktop</label>
      <small id="setup-scope">Leave unchecked to receive a manual token and keep Codex settings unchanged. <SetupScope/></small>
    </div>
    <Permissions/>
    {error && <p role="alert">{error}</p>}
    <div><button className="button primary" disabled={busy}>Connect project</button></div>
  </form>;
}

function Token({name, token, close}: {name: string; token: string; close: () => void}) {
  return <Modal title="Save your project token now" onClose={() => {if (window.confirm('Close the token without confirming you saved it?')) close();}}>
    <div className="form-fields">
      <p>This token grants access to {name}. Store it in a secret manager. You can replace it later, but you cannot reveal it again.</p>
      <label>ATLAS_PROJECT_TOKEN<input data-autofocus type="password" readOnly autoComplete="off" value={token} onFocus={e => e.target.select()}/></label>
      <div className="sp-actions"><CopyButton text={token} label="Copy token"/>
        <button className="button primary" onClick={close}>I’ve saved the token</button></div>
    </div>
  </Modal>;
}

function Workspace({project, update, remove, connect, tab, setTab, agentUrl, initialError}: {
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
  const {data, error: loadError} = useQuery<Overview>(base + '/open', {}, revision);
  const refresh = () => setRevision(v => v + 1);
  function navigate(name: Tab) {
    setTab(name); if (name === 'Codex Desktop' || name === 'Project settings') refresh(); setError(''); setNotice('');
  }
  async function run(action: () => Promise<void>) {
    setBusy(true); setError(''); setNotice('');
    try {await action();} catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }
  if (!mounted) return null;
  const confirmLabels = {
    rotate: ['Replace project token?', 'This immediately revokes the old manual token. Update any clients using that token after saving its replacement.', 'Replace token'],
    delete: ['Disconnect project?', 'This revokes access and removes unmodified ATLAS entries from untracked Codex settings. The folder and its .atlas records stay in place.', 'Revoke access']
  };
  return <div className="sp-page project-workspace">
    {createPortal(<div className="project-title">
      <h1 title={project.root}>{project.name}</h1>
    </div>, document.getElementById('views')!)}
    {createPortal(<div className="sp-actions">
        <small className="permission">{project.paused ? 'Paused' : project.writable ? 'Agents can propose' : 'Agents read only'}</small>
        <button className="button secondary" disabled={busy} onClick={() => {setError(''); setNotice(''); refresh();}}><RefreshCw size={14}/>Reload</button>
        <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
          update(await post<Project>(base + '/pause', {paused: !project.paused})); refresh();
        })}>{project.paused ? <><Play size={14}/>Resume access</> : <><Pause size={14}/>Pause access</>}</button>
      </div>
    , document.getElementById('access')!)}
    {['views','settings'].map((target,i) => createPortal(
      <nav aria-label={i ? 'Configuration' : 'Project views'}>{tabs.slice(i ? 2 : 0, i ? undefined : 2).map(([name, Icon]) =>
        <button key={name} disabled={busy} aria-current={tab === name ? 'page' : undefined} onClick={() => navigate(name)}>
          <Icon size={17}/>{name}</button>)}</nav>, document.getElementById(target)!, target))}
    {data && <Compact base={base} name={project.name} head={data.head} refresh={() => {refresh(); navigate('Explorer');}}/>}
    <p className="agent-context">Working files · Commit changes to <code>.atlas</code> with Git to update Timeline.</p>
    {project.paused && <p className="sp-note">Agent access is paused. You can still inspect and edit the folder here.</p>}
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
        void run(async () => {
          update(await post<Project>(base + '/options', settings));
          refresh(); setNotice('Project settings saved.');
        });
      }}>
        <h2>Agent permissions</h2>
        <Permissions project={project}/>
        <div><button className="button primary" disabled={busy}>Save permissions</button></div>
      </form>
      <section>
        <h2>Connected folder</h2><code>{project.root}</code>
        <div className="sp-actions">
          <button className="sp-chip danger" disabled={busy} onClick={() => setConfirming('delete')}>Disconnect project</button>
        </div>
      </section>
    </>}
    {(tab === 'Explorer' || tab === 'Graph') && (data ?
      <Studio key={data.head} {...{base, data, refresh, tab, setTab}} root={project.root} setup={() => navigate('Codex Desktop')}/> :
      !loadError && <p role="status">Loading expertise…</p>)}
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
      <small>Activity reflects the last observed events. Open Records to review proposals from Codex.</small>
      {h && <dl className="health">
        {Object.entries({'Hook received': time(h.lastEvent), 'Hint issued': time(h.lastHint), 'Brief requested': time(h.lastOpen),
          'Proposal saved': time(h.lastSave), 'Pending': h.pending, 'Replayed': h.replayed}).map(([item, value]) =>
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
