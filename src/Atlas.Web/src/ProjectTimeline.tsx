import { useEffect, useState } from 'react';
import { FolderGit2, Pause, Play, Plus, Trash2 } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { Modal } from './Dialogs';
import ProjectTree from './ProjectTree';

interface Project { id: string; name: string; root: string; paused: boolean; created: string }
interface ProjectSetup { project: Project; token: string; agentUrl: string }
export default function ProjectTimeline() {
  const [projects, setProjects] = useState<Project[]>([]);
  const [agentUrl, setAgentUrl] = useState('');
  const [selected, setSelected] = useState('');
  const [token, setToken] = useState('');
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [confirming, setConfirming] = useState<'rotate' | 'delete' | null>(null);
  const [error, setError] = useState('');
  const project = projects.find(p => p.id === selected);
  useEffect(() => {
    let disposed = false;
    void request<{projects: Project[]; agentUrl: string}>('/projects').then(data => {
      if (disposed) return;
      setProjects(data.projects); setSelected(data.projects[0]?.id ?? ''); setAgentUrl(data.agentUrl);
    }).catch(e => {if (!disposed) setError(errorMessage(e));}).finally(() => {if (!disposed) setLoading(false);});
    return () => {disposed = true;};
  }, []);
  async function run(action: () => Promise<void>) {
    setBusy(true); setError('');
    try {await action();} catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }
  function select(id: string) {
    setToken(''); setError(''); setSelected(id);
  }

  return <div className="sp-browser">
    <aside className="sp-index" aria-label="Repositories">
      <button className="button secondary" disabled={busy || loading} onClick={() => select('')}><Plus size={15}/>Add project</button>
      {projects.map(p => <button key={p.id} aria-current={selected === p.id || undefined} title={p.root}
        className="sp-index-item" disabled={busy} onClick={() => {if (selected !== p.id) select(p.id);}}>
        <FolderGit2 size={16}/>{p.name}{p.paused && <small>Paused</small>}
      </button>)}
    </aside>
    <div className="sp-scroll" key={selected}><div className="sp-page">
      {error && <p role="alert">{error}</p>}
      {loading ? <p role="status">Loading projects…</p> : !project ?
        <form className="form-fields" onSubmit={event => {
          event.preventDefault();
          const data = new FormData(event.currentTarget);
          void run(async () => {
            const setup = await post<ProjectSetup>('/projects', {name: data.get('name'), root: data.get('root')});
            setProjects(old => [...old, setup.project]); setAgentUrl(setup.agentUrl);
            setSelected(setup.project.id); setToken(setup.token);
          });
        }}>
          <h1>Connect a repository</h1>
          <div>Give new Codex chats access to relevant earlier turns in this checkout. Other projects and worktrees stay separate.</div>
          <label>Project name<input name="name" maxLength={100} required placeholder="Simulation editor" autoComplete="off"/></label>
          <label>Absolute path to Git root<input name="root" maxLength={4096} required placeholder="/home/me/code/editor" autoComplete="off" spellCheck={false}/></label>
          <label className="checkbox-field"><input type="checkbox" required/>
            Allow ATLAS to save prompts, final answers, Git metadata and file paths from supported edits locally for this checkout.</label>
          <small>Keep sensitive content out of captured chats. You can pause capture and recall, or delete the timeline permanently.</small>
          <div className="sp-actions"><button className="button primary" disabled={busy}>Connect project</button>
            {projects.length > 0 && <button type="button" className="button secondary" disabled={busy}
              onClick={() => select(projects[0].id)}>Cancel</button>}</div>
        </form> :
        <>
          <h1>{project.name}</h1>
          <p><code>{project.root}</code></p>
          <div className="sp-actions">
            <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
              const updated = await post<Project>('/projects/' + project.id + '/pause', {paused: !project.paused});
              setProjects(old => old.map(item => item.id === updated.id ? updated : item));
            })}>{project.paused ? <><Play size={14}/>Resume capture</> : <><Pause size={14}/>Pause capture</>}</button>
            <button className="sp-chip" disabled={busy} onClick={() => setConfirming('delete')}><Trash2 size={14}/>Delete project</button>
          </div>
          {project.paused && <p role="status">Capture and recall paused. Earlier turns remain available here.</p>}
          {token && <div className="form-fields">
            <strong>Save your project token now</strong>
            <div>ATLAS only shows this token once. Store it in a secret manager before leaving this page.</div>
            <label>ATLAS_PROJECT_TOKEN<input type="password" readOnly autoComplete="off" value={token} onFocus={e => e.target.select()}/></label>
            <div className="sp-actions"><button className="button secondary" onClick={() => void run(() => navigator.clipboard.writeText(token))}>Copy token</button>
              <button className="button primary" onClick={() => setToken('')}>I’ve saved the token</button></div>
          </div>}
          <details className="sp-edit" open={!!token}>
            <summary>Connect Codex</summary>
            <p>Set <code>ATLAS_PROJECT_TOKEN</code> and <code>ATLAS_AGENT_URL</code> (<code>{agentUrl}</code>) only for local Codex launches in this trusted project. Use the separate project token for capture and recall. Keep it out of tracked files.</p>
            <p>With Atlas on your PATH, merge these entries into the trusted project’s <code>.codex/config.toml</code>. Restart Codex and review the hooks in Settings or with <code>/hooks</code>.</p>
            <p>Include the optional PostToolUse hook to record file paths from supported apply_patch edits. ATLAS does not capture patch content through this hook.</p>
            <pre>{config}</pre>
            <button className="button secondary" disabled={busy} onClick={() => setConfirming('rotate')}>Replace project token</button>
          </details>
          <ProjectTree projectId={project.id}/>
          {confirming === 'rotate' && <Modal title="Replace project token?" onClose={() => setConfirming(null)}>
            <div className="form-fields">
              <p>The old token will stop working immediately. Update your local Codex environment with the new token. Your timeline will stay intact.</p>
              <div className="sp-actions">
                <button data-autofocus className="button secondary" onClick={() => setConfirming(null)}>Cancel</button>
                <button className="button primary" onClick={() => {
                  setConfirming(null);
                  void run(async () => {
                    const setup = await post<ProjectSetup>('/projects/' + project.id + '/rotate');
                    setAgentUrl(setup.agentUrl); setToken(setup.token);
                  });
                }}>Replace token</button>
              </div>
            </div>
          </Modal>}
          {confirming === 'delete' && <Modal title="Delete project?" onClose={() => {if (!busy) setConfirming(null);}}>
            <div className="form-fields">
              <p>This permanently deletes the ATLAS timeline for <strong>{project.name}</strong> and revokes the token. Your Git checkout stays in place.</p>
              <div className="sp-actions">
                <button data-autofocus className="button secondary" disabled={busy} onClick={() => setConfirming(null)}>Cancel</button>
                <button className="button primary" disabled={busy} onClick={() => {
                  setConfirming(null);
                  void run(async () => {
                    await post('/projects/' + project.id + '/delete');
                    const remaining = projects.filter(p => p.id !== project.id);
                    setProjects(remaining); select(remaining[0]?.id ?? '');
                  });
                }}>Delete timeline</button>
              </div>
            </div>
          </Modal>}
        </>}
    </div></div>
  </div>;
}

const config = '[mcp_servers.atlas_project]\ncommand = "Atlas"\nargs = ["--project-mcp"]\nenv_vars = ["ATLAS_PROJECT_TOKEN", "ATLAS_AGENT_URL"]\n' +
  ['SessionStart', 'UserPromptSubmit', 'PostToolUse', 'Stop', 'Interrupt'].map(event =>
    '\n[[hooks.' + event + ']]\n' + (event === 'PostToolUse' ? 'matcher = "^apply_patch$"\n' : '') +
    '[[hooks.' + event + '.hooks]]\ntype = "command"\ncommand = "Atlas --codex-hook"\ntimeout = 4\n').join('');
