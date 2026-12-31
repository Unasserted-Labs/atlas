import { useState } from 'react';
import { FolderOpen, Plus } from 'lucide-react';
import { errorMessage, post, useQuery } from './api';
import { Modal } from './Dialogs';
import type { Desktop } from './Desktop';

export type Specialist = {
  id: string; name: string; description: string; aliases: string[]; paths: string[]; parentId?: string;
  source?: string; compatibleWith?: string[];
};
type Dependency = {alias: string; revision: string; specialistId?: string; digest: string; source?: string; target?: string};
export type Catalog = {
  specialists: Specialist[]; versions: Record<string, string>; dependencies: Dependency[];
  pinnedSpecialists: Pick<Specialist, 'id' | 'name'>[];
};
type Action = {type: 'specialist'; current?: Specialist; version?: string}
  | {type: 'dependency'; current?: Dependency} | {type: 'remove'; current: Dependency};
type Props = {base: string; desktop?: Desktop; reload: (message: string) => void};

export function Specialists({base, desktop, refresh, reload}: Props & {refresh: number}) {
  const [action, edit] = useState<Action>();
  const {data, error} = useQuery<Catalog>(base + '/catalog', {}, refresh);
  if (!data) return error ? <p role="alert">{error}</p> : <p role="status">Reading specialists…</p>;
  return <main className="timeline-scroll">
    <div className="folder-history paper">
      <div className="sp-actions section-heading">
        <h1>Specialists</h1>
        <button className="button secondary" onClick={() => edit({type:'specialist'})}><Plus size={15}/>New specialist</button>
      </div>
      <p>Organize related records under a shared name. Each record can belong to several specialists.</p>
      {data.specialists.map(s => <article className="catalog-row" key={s.id}>
        <div>
          <h2>{s.name}</h2>
          <small><code>{s.id}</code>{s.parentId && ' · Child of ' + s.parentId}</small>
          {s.description && <p>{s.description}</p>}
          {!!s.aliases.length && <div>Aliases · {s.aliases.join(', ')}</div>}
          {!!s.paths.length && <div>Paths · <code>{s.paths.join(', ')}</code></div>}
          {s.source && <div>Source · <code>{s.source}</code><br/>Compatible with · {s.compatibleWith?.join(', ')}</div>}
        </div>
        <button className="sp-chip" aria-label={'Edit ' + s.name}
          onClick={() => edit({type:'specialist', current:s, version:data.versions[s.id]})}>Edit</button>
      </article>)}
      <section aria-label="Pinned dependencies">
        <div className="sp-actions section-heading">
          <h2>Pinned dependencies</h2>
          <button className="button secondary" onClick={() => edit({type:'dependency'})}><Plus size={15}/>Pin dependency</button>
        </div>
        <p>Consult read-only guidance from another folder at an exact Git revision. Pinned files travel with this folder.</p>
        {data.dependencies.map(d => <article key={d.alias} className="catalog-row">
          <div><strong>{d.alias}</strong> · {d.specialistId || 'All specialists'}
            {d.target && <span> · Target <code>{d.target}</code></span>}
            {d.source && <div>Source · <code>{d.source}</code></div>}
            <div>Revision · <code>{d.revision}</code></div>
          </div>
          <div className="sp-actions">
            <button className="sp-chip" aria-label={'Update ' + d.alias}
              onClick={() => edit({type:'dependency', current:d})}>Update</button>
            <button className="sp-chip danger" aria-label={'Remove ' + d.alias}
              onClick={() => edit({type:'remove', current:d})}>Remove</button>
          </div>
        </article>)}
      </section>
      {action && <Editor {...{base, desktop, action}} specialists={data.specialists} close={() => edit(undefined)}
        reload={message => {edit(undefined); reload(message);}}/>}
    </div>
  </main>;
}

function Editor({base, desktop, action, specialists, close, reload}: Props & {
  action: Action; specialists: Specialist[]; close: () => void;
}) {
  const [busy, wait] = useState(false);
  const [error, fail] = useState('');
  const [source, pick] = useState('');
  const specialist = action.type === 'specialist' ? action.current : undefined;
  const pin = action.type === 'specialist' ? undefined : action.current;
  const title = action.type === 'specialist' ? specialist ? 'Edit specialist' : 'New specialist' :
    action.type === 'remove' ? 'Remove dependency' : pin ? 'Update dependency' : 'Pin dependency';
  async function run(work: () => Promise<void>) {
    if (busy) return;
    wait(true); fail('');
    try { await work(); } catch (e) { fail(errorMessage(e)); } finally { wait(false); }
  }
  async function save(form: FormData) {
    const value = (key: string) => String(form.get(key) ?? '');
    const lines = (key: string) => value(key).split('\n').map(s => s.trim()).filter(Boolean);
    if (action.type === 'specialist') {
      const compatibleWith = lines('compatibleWith');
      await post(base + '/specialist', {specialist: {
        id: specialist?.id ?? value('id'), name: value('name'), description: value('description'),
        aliases: lines('aliases'), paths: lines('paths'), parentId: value('parentId') || undefined,
        source: value('publisher').trim() || undefined, compatibleWith: compatibleWith.length ? compatibleWith : undefined,
      }, version: action.version});
      reload('Saved specialist ' + value('name') + '.');
    } else if (action.type === 'remove') {
      await post(base + '/dependency/remove', {alias: action.current.alias, expected: action.current.digest});
      reload('Removed dependency ' + action.current.alias + '.');
    } else {
      const alias = pin?.alias ?? value('alias');
      await post(base + '/dependency', {alias, source, revision: value('revision'), specialistId: value('specialistId') || undefined,
        update: !!pin, expected: pin?.digest, target: value('target').trim() || undefined});
      reload('Pinned ' + alias + ' at ' + value('revision') + '.');
    }
  }
  return <Modal title={title} onClose={() => {if (!busy) close();}}>
    <form className="form-fields" onSubmit={e => {
      e.preventDefault();
      const form = new FormData(e.currentTarget);
      void run(() => save(form));
    }}>
      {action.type === 'specialist' ? <>
        <label>Name<input name="name" data-autofocus required maxLength={100} defaultValue={specialist?.name}/></label>
        <div className="field-pair">
          <label>Specialist ID<input name="id" required readOnly={!!specialist} defaultValue={specialist?.id} maxLength={80}
            placeholder="stable-id" spellCheck={false}/></label>
          <label>Parent specialist<select name="parentId" defaultValue={specialist?.parentId || ''}>
            <option value="">None</option>
            {specialists.filter(s => s.id !== specialist?.id).map(s => <option key={s.id} value={s.id}>{s.name}</option>)}
          </select></label>
        </div>
        <label>Description<textarea name="description" maxLength={1000} defaultValue={specialist?.description}/></label>
        <label>Aliases, one per line<textarea name="aliases" defaultValue={specialist?.aliases.join('\n')}/></label>
        <label>Paths, one per line<textarea name="paths" defaultValue={specialist?.paths.join('\n')}/></label>
        <details open={!!specialist?.source}>
          <summary>Release compatibility</summary>
          <div className="form-fields">
            <p>For a published specialist, supply both fields. Saving writes local files only.</p>
            <label>Source URL<input type="url" name="publisher" defaultValue={specialist?.source}
              autoComplete="off" placeholder="https://example.org/handbook" spellCheck={false}/></label>
            <label>Compatible releases, one per line<textarea name="compatibleWith" spellCheck={false}
              defaultValue={specialist?.compatibleWith?.join('\n')} placeholder="2026.1"/></label>
          </div>
        </details>
      </> : <>
        {pin && <p className="sp-original">{pin.alias} · <code>{pin.revision}</code>
          {pin.source && <><br/><code>{pin.source}</code> · Target {pin.target}</>}
        </p>}
        {action.type === 'remove' ? <p>This removes the pinned copy from this folder. The source stays in place.</p> : <>
          <p>Review the source first. Everyone with access to this folder can read the pinned files.</p>
          {!pin && <label>Alias<input name="alias" data-autofocus required autoComplete="off" placeholder="handbook"/></label>}
          <div className="folder-field">
            <label htmlFor="dependency-source">Source folder</label>
            <div>
              <input id="dependency-source" required value={source} onChange={e => pick(e.target.value)} autoComplete="off"
                maxLength={4096} placeholder="Full path to a trusted ATLAS folder"/>
              {desktop && <button type="button" className="button secondary" aria-label="Browse for source folder"
                disabled={busy} onClick={() => void run(async () => {
                  const path = await desktop.call('chooseFolder');
                  if (path) pick(path);
                })}><FolderOpen size={16}/>Browse…</button>}
            </div>
          </div>
          <label>Git revision<input name="revision" required placeholder="Full commit ID" spellCheck={false}/></label>
          <div className="field-pair">
            <label>Specialist ID<input name="specialistId" defaultValue={pin?.specialistId} readOnly={!!pin?.source}
              placeholder="Required for releases"/></label>
            <label>Target release<input name="target" defaultValue={pin?.target} required={!!pin?.target}
              placeholder="Exact version, if published" autoComplete="off" spellCheck={false}/></label>
          </div>
        </>}
      </>}
      {error && <p role="alert">{error}</p>}
      <div className="sp-actions">
        <button type="button" className="button secondary" disabled={busy} onClick={close}>Cancel</button>
        <button className="button primary" disabled={busy}>{action.type === 'specialist' ? 'Save specialist' : title}</button>
      </div>
    </form>
  </Modal>;
}
