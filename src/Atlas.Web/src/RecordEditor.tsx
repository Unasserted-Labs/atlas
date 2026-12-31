import { useState } from 'react';
import { errorMessage, post } from './api';
import { Modal } from './Dialogs';
import type { Specialist } from './Specialists';

const kinds = ['decision', 'principle', 'experience', 'procedure', 'fact', 'preference', 'hypothesis',
  'requirement', 'failure', 'measurement', 'question', 'discovery', 'correction'];

function requiredFacts(value: string): Record<string, string[]> | undefined {
  if (!value.trim()) return;
  try {
    const when = JSON.parse(value);
    if (when && typeof when === 'object' && !Array.isArray(when) &&
      Object.values(when).every(values => Array.isArray(values) && values.every(v => typeof v === 'string'))) return when;
  } catch { /* Show one actionable error for malformed input or the wrong shape. */ }
  throw new Error('Enter a JSON object mapping fact names to arrays of allowed strings.');
}

export type Lesson = {
  id: string; kind: string; scope: string; title: string; body: string; evidence: string;
  origin: string; key?: string; choice?: string; path?: string; revision?: string; eventId?: string;
  specialists?: string[]; supersedes?: string; when?: Record<string,string[]>; sources?: string[];
  limitations?: string; appliesWhen?: string; check?: string; author?: string; created?: string;
  dirty?: boolean; sourceOrigin?: string;
};
export type VersionedLesson = {lesson: Lesson; version: string; replacedBy?: string | null};

export function RecordEditor({base, previous, close, saved, specialists}: {
  specialists: Specialist[];
  base: string; previous?: VersionedLesson; close: () => void; saved: (id: string) => void;
}) {
  const [busy, wait] = useState(false);
  const [error, fail] = useState('');
  const initial = previous?.lesson;
  const [kind, setKind] = useState(initial?.kind ?? 'decision');
  const uncertain = kind === 'question' || kind === 'hypothesis';

  async function submit(form: HTMLFormElement) {
    if (busy) return;
    const fields = new FormData(form);
    const value = (name: string) => String(fields.get(name) ?? '');
    wait(true); fail('');
    try {
      const assigned = fields.getAll('specialists').map(String);
      const sources = value('sources').split('\n').filter(Boolean);
      const lesson: Lesson = {
        ...initial,
        id: initial?.id ?? value('id'), kind,
        origin: initial?.origin ?? 'desktop', title: value('title'), scope: value('scope'),
        body: value('body'), evidence: value('evidence'), key: value('key') || undefined,
        choice: value('choice') || undefined, path: value('path') || undefined,
        revision: value('revision') || undefined, sourceOrigin: value('sourceOrigin') || undefined,
        specialists: assigned.length || initial?.specialists ? assigned : undefined, supersedes: value('supersedes') || undefined,
        when: requiredFacts(value('when')), sources: sources.length || initial?.sources ? sources : undefined,
        limitations: value('limitations') || undefined, appliesWhen: value('appliesWhen') || undefined,
        check: value('check') || undefined,
      };
      // Keep the version shown when editing began. Never overwrite another writer's changes.
      await post(base + '/save', {lesson, version: previous?.version});
      saved(lesson.id);
    } catch (e) {fail(errorMessage(e)); wait(false);}
  }
  return <Modal title={previous ? 'Edit record' : 'New record'} onClose={() => {if (!busy) close();}}>
    <form className="form-fields record-editor" onSubmit={e => {e.preventDefault(); void submit(e.currentTarget);}}>
      <small>Keep secrets, personal paths and private notes out of shared files.</small>
      <label>Title<input data-autofocus name="title" required maxLength={256} defaultValue={initial?.title}/></label>
      <div className="field-pair">
        <label>Record ID<input name="id" required maxLength={80} readOnly={!!initial} defaultValue={initial?.id}
          placeholder="lowercase-with-hyphens" spellCheck={false} autoComplete="off"/></label>
        <label>Kind<select name="kind" value={kind} onChange={e => setKind(e.target.value)}>
          {kinds.map(kind => <option key={kind}>{kind}</option>)}
        </select></label>
      </div>
      <label>Scope<input name="scope" required maxLength={256} defaultValue={initial?.scope}
        placeholder="Where does this apply?"/></label>
      <label>Reason and limits<textarea name="body" required maxLength={32000} rows={4} defaultValue={initial?.body}
        placeholder="Explain the lesson and when to reconsider it."/></label>
      <label>Evidence<textarea rows={2} name="evidence" required maxLength={1024} defaultValue={initial?.evidence}
        placeholder="Cite a source someone else can check."/></label>
      {uncertain && <small>Questions and hypotheses are searchable. They cannot set or replace decisions.</small>}
      {(!uncertain || initial?.key) && <div>
        <div className="field-pair">
          <label>Decision key<input name="key" maxLength={256} defaultValue={initial?.key}/></label>
          <label>Choice<input name="choice" maxLength={256} defaultValue={initial?.choice}/></label>
        </div>
        <small>Optional pair. Reuse a scope and key to flag a competing choice.</small>
      </div>}
      <details open={!!(initial?.specialists?.length || initial?.when || initial?.supersedes || initial?.appliesWhen)}>
        <summary>Specialists and conditions</summary>
        <div className="form-fields">
          <fieldset className="specialist-options">
            <legend>Linked specialists</legend>
            {!specialists.length && <small>Create specialists in the Specialists tab to link them here.</small>}
            {Array.from(new Set([...(initial?.specialists ?? []), ...specialists.map(s => s.id)])).map(id => {
              const specialist = specialists.find(s => s.id === id);
              return <label className="checkbox-field" key={id}><input type="checkbox" name="specialists"
                defaultChecked={initial?.specialists?.includes(id)} value={id}/>{specialist?.name} <code>{id}</code></label>;
            })}
          </fieldset>
          {(!uncertain || initial?.supersedes) && <label>Supersedes<input name="supersedes" defaultValue={initial?.supersedes} maxLength={80}
            placeholder="ID of the previous record"/></label>}
          <label>Applies when<textarea rows={2} name="appliesWhen" maxLength={1000} defaultValue={initial?.appliesWhen}/></label>
          <label>Required facts (JSON)<textarea name="when" rows={2}
            defaultValue={initial?.when ? JSON.stringify(initial.when) : ''}
            placeholder={'{"platform":["windows","macos"]}'}/></label>
          <small>For each fact, list the values that allow this advice to apply.</small>
          <label>Limitations<textarea rows={2} name="limitations" maxLength={1000} defaultValue={initial?.limitations}/></label>
        </div>
      </details>
      <details open={!!(initial?.path || initial?.revision || initial?.sources?.length || initial?.sourceOrigin)}>
        <summary>Source reference</summary>
        <div className="field-pair">
          <label>Source path<input name="path" maxLength={512} defaultValue={initial?.path}/></label>
          <label>Source revision<input name="revision" maxLength={256} defaultValue={initial?.revision}/></label>
        </div>
        <div className="form-fields">
          <label>Source origin<input name="sourceOrigin" maxLength={256} defaultValue={initial?.sourceOrigin}/></label>
          <label>Sources, one per line<textarea rows={2} name="sources" defaultValue={initial?.sources?.join('\n')}/></label>
          <label>How to verify<textarea rows={2} name="check" maxLength={1000} defaultValue={initial?.check}/></label>
        </div>
      </details>
      <small>Origin · {initial?.origin ?? 'desktop'}
        {initial?.eventId && <> · Event ID <code>{initial.eventId}</code></>}</small>
      {error && <div role="alert">{error}</div>}
      <div className="sp-actions">
        <button type="button" className="button secondary" disabled={busy} onClick={close}>Cancel</button>
        <button className="button primary" disabled={busy}>Save record</button>
      </div>
    </form>
  </Modal>;
}
