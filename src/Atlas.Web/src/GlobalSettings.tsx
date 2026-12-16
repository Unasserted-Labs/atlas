import { useEffect, useState } from 'react';
import { ExternalLink } from 'lucide-react';
import { errorMessage, post, request } from './api';
import { Modal } from './Dialogs';
import { libraryApi } from './specialistApi';
import type { Library, Specialist } from './specialistApi';
import { applyTheme, readTheme } from './theme';
import type { ThemeMode } from './theme';

interface Auth {connected: boolean; email?: string; detail: string; planEnabled: boolean}
interface Permissions {name: string; specialists: string[]; readAll: boolean; contributeTo?: string; inference: boolean}
interface Grant {id: string; permissions: Permissions}
interface Setup {token: string; command: string; arguments: string[]; url: string}
const desktop = navigator.userAgent.includes('AtlasDesktop/');

export function GlobalSettings({library, connectChatGpt, onClose, onSaved}: {
  library: Library; connectChatGpt: boolean; onClose: () => void; onSaved: () => Promise<void>
}) {
  const {provider} = library;
  const [tab, setTab] = useState('Provider');
  const [mode, setMode] = useState(connectChatGpt ? 'chatgpt' : provider.mode);
  const [model, setModel] = useState(provider.mode === 'demo' ? '' : provider.model);
  const [auth, setAuth] = useState<Auth>();
  const [models, setModels] = useState<{id: string; label: string}[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  async function run(action: () => Promise<void>) {
    setBusy(true); setError(''); setNotice('');
    try {await action(); await onSaved();} catch (e) {setError(errorMessage(e));} finally {setBusy(false);}
  }
  useEffect(() => {
    if (mode !== 'chatgpt') return;
    const update = () => request<Auth>('/provider/auth/status').then(setAuth).catch(e => setError(errorMessage(e)));
    void update(); window.addEventListener('focus', update);
    return () => window.removeEventListener('focus', update);
  }, [mode]);
  useEffect(() => {
    if (mode !== 'chatgpt' || !auth?.connected) return;
    request<{models: typeof models}>('/provider/models').then(result => {
      setModels(result.models);
      setModel(old => result.models.some(m => m.id === old) ? old : result.models[0]?.id || '');
    }).catch(e => setError(errorMessage(e)));
  }, [mode, auth?.connected]);
  return <Modal title="Settings" onClose={onClose}>
    <nav className="settings-tabs" aria-label="Settings sections">{['Provider','Connections','Data'].map(section =>
      <button aria-current={tab === section} key={section} disabled={busy}
        onClick={() => {setTab(section);setError('');setNotice('');}}>{section}</button>)}</nav>
    {tab === 'Provider' && <div className="form-fields">
      <label>Model provider<select value={mode} onChange={e => setMode(e.target.value as typeof mode)}>
        <option value="demo">Demo · local only</option><option value="openai">OpenAI API</option><option value="chatgpt">ChatGPT subscription</option>
      </select></label>
      {mode === 'demo' && <p>View saved knowledge and record observations offline. Generated answers and web research require a provider.</p>}
      {mode === 'openai' && <p>Set OPENAI_API_KEY in the environment that launches ATLAS. API usage is billed separately.</p>}
      {mode === 'chatgpt' && <>
        <p>{auth?.email} {auth?.detail}</p>
        {auth?.connected ? <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
          await post('/provider/auth/logout'); setAuth(await request<Auth>('/provider/auth/status')); setModels([]);
        })}>Disconnect ChatGPT</button> : desktop ?
          <a className="button secondary" href="/?connect=chatgpt" target="_blank" rel="noreferrer"><ExternalLink size={15}/>Continue in browser</a> :
          <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
            const {authorizationUrl} = await post<{authorizationUrl: string}>('/provider/auth/start');
            const url = new URL(authorizationUrl);
            if (url.protocol !== 'https:' || url.hostname !== 'auth.openai.com') throw Error('Unexpected sign-in address.');
            location.assign(url.href);
          })}>Sign in with ChatGPT</button>}
      </>}
      {mode !== 'demo' && <label>Model{mode === 'chatgpt' && models.length > 0 ?
        <select value={model} onChange={e => setModel(e.target.value)}>{models.map(m => <option key={m.id} value={m.id}>{m.label || m.id}</option>)}</select> :
        <input maxLength={150} value={model} onChange={e => setModel(e.target.value)} placeholder="Model ID"/>}</label>}
      <button className="button primary" disabled={busy || (mode === 'chatgpt' && !auth?.planEnabled)}
        onClick={() => void run(async () => {await post('/provider/config', {mode, model:model.trim() || undefined}); setNotice('Provider saved.');})}>Save provider</button>
      <small>{provider.label} · {provider.detail}</small>
      <label>Appearance<select defaultValue={readTheme()} onChange={e => applyTheme(e.target.value as ThemeMode)}>
        <option value="system">System</option><option value="light">Light</option><option value="dark">Dark</option>
      </select></label>
    </div>}
    {tab === 'Connections' && <Connections heads={library.specialists}/>}
    {tab === 'Data' && <div className="form-fields">
      <label className="checkbox-field"><input type="checkbox" disabled={busy} defaultChecked={library.policy.enabled}
        onChange={event => {const button = event.currentTarget; const enabled = button.checked; void run(async () => {
          try {await libraryApi.policy({enabled});} catch (e) {button.checked = !enabled; throw e;}
        });}}/>Allow learning</label>
      <p>Turning learning off blocks new research and knowledge updates, including pending publications. Session history remains available.</p>
      <small>Up to {library.concurrency} concurrent calls · {library.timeoutSeconds} seconds maximum per call</small>
      <a className="button secondary" href="/api/library/export" download>Download knowledge as JSON</a>
      <p>The export contains all revisions and evidence. For a complete backup, quit ATLAS and privately copy the specialists-v2 directory, including sessions and credentials.</p>
    </div>}
    {error && <p role="alert">{error}</p>}{notice && <p role="status">{notice}</p>}
    <footer><button className="button secondary" onClick={onClose}>Done</button></footer>
  </Modal>;
}

function Connections({heads}: {heads: Specialist[]}) {
  const [grants, setGrants] = useState<Grant[]>([]);
  const [setup, setSetup] = useState<Setup>();
  const [selected, setSelected] = useState<string[]>([]);
  const [all, setAll] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const active = heads.filter(h => !h.catalog.archived);
  const label = (id: string) => heads.find(h => h.specialistId === id)?.name ?? 'Unavailable';
  async function refresh() {
    const data = await request<{connections: Grant[]; error?: string}>('/connections');
    setGrants(data.connections); setError(data.error || '');
  }
  useEffect(() => {void refresh().catch(e => setError(errorMessage(e)));}, []);
  if (setup) return <div className="form-fields">
    <h3>Connect your agent</h3>
    <p>Save the token in your secret manager now. ATLAS shows it once. Pass it to the agent as ATLAS_AGENT_TOKEN.</p>
    <label>Access token<input type="password" readOnly value={setup.token} onFocus={e => e.target.select()}/></label>
    <button className="button secondary" onClick={() => navigator.clipboard.writeText(setup.token).catch(e => setError(errorMessage(e)))}>Copy token</button>
    <label>Codex configuration<textarea rows={8} readOnly value={'[mcp_servers.atlas]\ncommand = ' + JSON.stringify(setup.command) +
      '\nargs = ' + JSON.stringify(setup.arguments) + '\nenv_vars = ["ATLAS_AGENT_TOKEN"]\n\n[mcp_servers.atlas.env]\nATLAS_AGENT_URL = "' + setup.url + '"'}/></label>
    {error && <p role="alert">{error}</p>}
    <button className="button primary" onClick={() => setSetup(undefined)}>I’ve saved the connection</button>
  </div>;
  return <div className="form-fields">
    {grants.map(({id, permissions:g}) => <div className="connection" key={id}>
      <div><strong>{g.name}</strong><small>{g.readAll ? 'All specialists' : g.specialists.map(label).join(', ')} · {g.contributeTo ? 'Contribute to ' + label(g.contributeTo) : 'Read only'}{g.inference && ' · Inference'}</small></div>
      <button className="button secondary" onClick={() => void post('/connections/' + id + '/revoke').then(refresh).catch(e => setError(errorMessage(e)))}>Revoke</button>
    </div>)}
    <form className="form-fields" onSubmit={async e => {
      e.preventDefault();setBusy(true);setError('');
      const data = new FormData(e.currentTarget);
      try {
        const result = await post<Setup>('/connections', {name:data.get('name'), specialists:all ? [] : selected, readAll:all,
          contributeTo:data.get('target') || null, inference:data.has('inference')});
        setSetup(result);setSelected([]);setAll(false);await refresh();
      } catch(e) {setError(errorMessage(e));} finally {setBusy(false);}
    }}>
      <h3>New connection</h3>
      <label>Connection name<input name="name" required maxLength={100} placeholder="e.g. Codex"/></label>
      <fieldset><legend>Readable specialists</legend>
        <label className="checkbox-field"><input type="checkbox" checked={all} onChange={e => setAll(e.target.checked)}/>All current and future specialists</label>
        {!all && active.map(h => <label key={h.specialistId} className="checkbox-field">
          <input type="checkbox" checked={selected.includes(h.specialistId)}
            onChange={e => setSelected(e.target.checked ? [...selected,h.specialistId] : selected.filter(v => v !== h.specialistId))}/>{h.name}
        </label>)}
        {!active.length && <small>Add a lesson in Specialists to choose individual access.</small>}
      </fieldset>
      <small>Access includes each selected specialist’s full history and evidence. Archiving keeps existing access. Revoke to remove access.</small>
      <label>Allow contributions to<select name="target"><option value="">No contributions</option>
        {active.filter(h => all || selected.includes(h.specialistId)).map(h => <option key={h.specialistId} value={h.specialistId}>{h.name}</option>)}
      </select></label>
      <label className="checkbox-field"><input type="checkbox" name="inference"/>Allow paid answers and research</label>
      <small>Research also requires a contribution destination. Local context and inspection use no model.</small>
      <button className="button primary" disabled={busy || (!all && !selected.length)}>Create connection</button>
      {error && <p role="alert">{error}</p>}
    </form>
  </div>;
}
