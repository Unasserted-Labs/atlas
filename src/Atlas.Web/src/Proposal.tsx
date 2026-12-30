import { useState } from 'react';
import { errorMessage, post } from './api';
import { Modal } from './Dialogs';

export type Lesson = {
  id: string; kind: string; scope: string; title: string; body: string; evidence: string;
  origin: string; status: string; key?: string; choice?: string; path?: string; revision?: string; eventId?: string;
};
export type VersionedLesson = {lesson: Lesson; version: string};

const kinds = ['decision', 'principle', 'experience', 'procedure', 'fact', 'preference', 'hypothesis'];
export const transitions: Record<string, string[]> = {
  proposed: ['accepted', 'rejected'],
  accepted: ['challenged', 'superseded'],
  challenged: ['accepted', 'superseded', 'rejected'],
  superseded: ['archived'],
  rejected: ['archived'],
  archived: [],
};

export type Action = {mode: 'create'} | {mode: 'edit' | 'review'; record: VersionedLesson};
const titles = {create: 'New proposal', edit: 'Edit proposal', review: 'Review record'};

export function Proposal({base, action, close, saved, warnings}: {
  base: string; action: Action; close: () => void; saved: (id: string, message: string) => void; warnings: string[];
}) {
  const [busy, wait] = useState(false);
  const [error, fail] = useState('');
  const previous = action.mode === 'create' ? undefined : action.record;
  const initial = previous?.lesson;

  async function submit(form: HTMLFormElement) {
    if (busy) return;
    const fields = new FormData(form);
    const value = (name: string) => String(fields.get(name) ?? '');
    wait(true); fail('');
    try {
      // Only use the version shown when this dialog opened. A stale write must fail.
      if (action.mode === 'review') {
        const {lesson, version} = action.record;
        const status = value('status');
        await post(base + '/review', {id: lesson.id, status, version});
        saved(lesson.id, 'Marked ' + lesson.id + ' as ' + status + '.');
      } else {
        const lesson: Lesson = {
          id: initial?.id ?? value('id'), kind: value('kind'), status: 'proposed',
          origin: initial?.origin ?? 'desktop', title: value('title'), scope: value('scope'),
          body: value('body'), evidence: value('evidence'), key: value('key') || undefined,
          choice: value('choice') || undefined, path: value('path') || undefined,
          revision: value('revision') || undefined, eventId: initial?.eventId,
        };
        await post(base + '/propose', {lesson, version: previous?.version});
        saved(lesson.id, 'Saved ' + lesson.id + ' as a proposal.');
      }
    } catch (e) {fail(errorMessage(e)); wait(false);}
  }
  return <Modal title={titles[action.mode]} onClose={() => {if (!busy) close();}}>
    <form className="form-fields proposal" onSubmit={e => {e.preventDefault(); void submit(e.currentTarget);}}>
      {action.mode === 'review' ? <>
        <div className="sp-original"><strong>{action.record.lesson.title}</strong>
          <p>{action.record.lesson.id} · {action.record.lesson.status}</p>
        </div>
        {warnings.map((warning, i) => <div className="record-warning" key={i}>{warning}</div>)}
        <p>Check the scope and evidence before changing this record’s status.
          {(initial?.path || initial?.revision) && ' Verify linked sources separately.'}</p>
        <label>New status
          <select data-autofocus name="status" required defaultValue="">
            <option value="" disabled>Choose a status</option>
            {transitions[action.record.lesson.status].map(status => <option key={status}>{status}</option>)}
          </select>
        </label>
      </> : <>
        <small>Keep credentials, personal paths and private notes out of shared files.</small>
        <label>Title<input data-autofocus name="title" required maxLength={256} defaultValue={initial?.title}/></label>
        <div className="proposal-pair">
          <label>Record ID<input name="id" required maxLength={80} readOnly={!!initial} defaultValue={initial?.id}
            placeholder="lowercase-with-hyphens" spellCheck={false} autoComplete="off"/></label>
          <label>Kind<select name="kind" defaultValue={initial?.kind ?? 'decision'}>
            {kinds.map(kind => <option key={kind}>{kind}</option>)}
          </select></label>
        </div>
        <label>Scope<input name="scope" required maxLength={256} defaultValue={initial?.scope}
          placeholder="Where does this apply?"/></label>
        <label>Reason and limits<textarea name="body" required maxLength={4096} rows={4} defaultValue={initial?.body}
          placeholder="Explain the lesson and when to reconsider it."/></label>
        <label>Evidence<input name="evidence" required maxLength={1024} defaultValue={initial?.evidence}
          placeholder="Cite a source someone else can check."/></label>
        <div>
          <div className="proposal-pair">
            <label>Decision key<input name="key" maxLength={256} defaultValue={initial?.key}/></label>
            <label>Choice<input name="choice" maxLength={256} defaultValue={initial?.choice}/></label>
          </div>
          <small>Optional pair. Reuse a scope and key to flag a competing choice.</small>
        </div>
        <details open={!!(initial?.path || initial?.revision)}>
          <summary>Source reference</summary>
          <div className="proposal-pair">
            <label>Source path<input name="path" maxLength={512} defaultValue={initial?.path}/></label>
            <label>Source revision<input name="revision" maxLength={256} defaultValue={initial?.revision}/></label>
          </div>
          <small>Verify linked evidence separately before accepting.</small>
        </details>
        <small>Origin · {initial?.origin ?? 'desktop'}
          {initial?.eventId && ' · Editing creates a fresh event ID.'}</small>
      </>}
      {previous && <small>Version <code>{previous.version}</code></small>}
      {error && <div role="alert">{error}</div>}
      <div className="sp-actions">
        <button type="button" className="button secondary" disabled={busy} onClick={close}>Cancel</button>
        <button className="button primary" disabled={busy}>{action.mode === 'review' ? 'Save review' : 'Save proposal'}</button>
      </div>
    </form>
  </Modal>;
}
