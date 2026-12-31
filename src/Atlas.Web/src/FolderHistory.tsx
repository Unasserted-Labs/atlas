import { useState } from 'react';
import { GitCommitHorizontal, ArrowRight, GitCompare } from 'lucide-react';
import { useQuery } from './api';
import type { Lesson, VersionedLesson } from './Proposal';

export const short = (id: string) => id.slice(0, 9);
export const time = (date: string) => new Date(date).toLocaleString();

export type Revision = {revision: string; date: string; summary: string};
type Props = {base: string; refresh: number};

export function FolderHistory({base, refresh, inspect}: Props & {inspect: (commit: Revision) => void}) {
  const {data, error} = useQuery<{commits: Revision[]}>(base + '/history', {}, refresh);
  const [search, filter] = useState('');
  const commits = data?.commits.filter(c => (c.summary + ' ' + c.revision).toLowerCase().includes(search.trim().toLowerCase()));
  return <div className="folder-history paper">
    <div className="toolbar">
      <h1>Timeline</h1>
      <input type="search" aria-label="Filter commits" placeholder="Summary or commit ID" value={search}
        onChange={e => filter(e.target.value)}/>
    </div>
    <p>Git commits that changed this <code>.atlas</code> folder. Open any commit to read records without changing your files.</p>
    {error ? <p role="alert">{error}</p> :
      !commits ? <p role="status">Reading Git history…</p> :
      !commits.length ? <p>{data?.commits.length ? 'No matching commits.' : 'No commits yet. Commit changes to .atlas with Git to start the timeline.'}</p> :
      <ol>
        {commits.map(c => <li key={c.revision}>
          <GitCommitHorizontal size={22}/>
          <button onClick={() => inspect(c)}>
            <span><strong>{c.summary || 'Untitled commit'}</strong><small>{time(c.date)} · <code title={c.revision}>{short(c.revision)}</code></small></span>
            <ArrowRight size={17}/>
          </button>
        </li>)}
      </ol>}
  </div>;
}

const labels: Record<keyof Lesson, string> = {
  id: 'Record ID', title: 'Title', status: 'Status', kind: 'Kind', scope: 'Scope', body: 'Reason and limits',
  evidence: 'Evidence', key: 'Decision key', choice: 'Choice', origin: 'Origin', path: 'Source path',
  revision: 'Source revision', eventId: 'Event ID', specialists: 'Specialists', supersedes: 'Supersedes',
  when: 'Required facts', sources: 'Sources', limitations: 'Limitations', appliesWhen: 'Applies when',
  check: 'How to verify', author: 'Author', created: 'Created', dirty: 'Uncommitted changes', sourceOrigin: 'Source origin',
};

function display(value: Lesson[keyof Lesson]) {
  if (value == null) return '—';
  if (Array.isArray(value)) return value.join('\n');
  return typeof value === 'string' ? value : JSON.stringify(value, null, 2);
}

export function CompareRecord({base, refresh, before, at}: Props & {before: Lesson; at: string}) {
  const {data, error} = useQuery<{records: VersionedLesson[]}>(base + '/open', {id: before.id}, refresh);
  if (error) return <p role="alert">{error}</p>;
  if (!data) return <p role="status">Reading working files…</p>;
  const after = data.records.find(r => r.lesson.id === before.id)?.lesson;
  const changed = (Object.keys(labels) as (keyof Lesson)[]).filter(k => display(before[k]) !== display(after?.[k]));
  return <div className="record-comparison">
    <h2><GitCompare size={18}/>Changes since <code>{short(at)}</code></h2>
    {!after && <p>This record is absent from the working files.</p>}
    {!changed.length && <p>No changes to this record.</p>}
    {changed.map(k => <div className="record-change" key={k}>
      <h3>{labels[k]}</h3>
      <div><small>Commit · {short(at)}</small><del>{display(before[k])}</del></div>
      <div><small>Working files</small><ins>{display(after?.[k])}</ins></div>
    </div>)}
  </div>;
}
