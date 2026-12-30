import { useEffect, useState } from 'react';
import { errorMessage, request } from './api';

export interface Project {
  id: string; name: string; root: string; paused: boolean; grantVersion: number; writable: boolean; autoContinue: boolean;
}
export interface ProjectSetup { project: Project; token: string; agentUrl: string }
export interface Specialist {
  id: string; name: string; description?: string; parent?: string; count: number;
}
export function requiredFacts(value: string): Record<string, string[]> | undefined {
  if (!value.trim()) return;
  try {
    const when = JSON.parse(value);
    if (when && typeof when === 'object' && !Array.isArray(when) &&
      Object.values(when).every(values => Array.isArray(values) && values.every(v => typeof v === 'string'))) return when;
  } catch { /* Show one actionable error for malformed input or the wrong shape. */ }
  throw new Error('Enter a JSON object mapping fact names to arrays of allowed strings.');
}

export interface Entry {
  id: string; specialist: string; kind: string; text: string; basis?: string; limitations?: string;
  when?: Record<string, string[]>; decision?: string; outcome?: string; origin?: string;
  reviewStatus?: string; title?: string; scope?: string;
  missingSources?: string[]; sourceChanged?: boolean;
  appliesWhen?: string; check?: string; dirty?: boolean; reason?: string;
  sources: string[]; supersedes?: string; created: string; active: boolean; author: string; revision?: string;
}
export interface Page { head: string; nextOffset?: number | null }
export interface Overview extends Page {
  specialists: Specialist[];
  health: { lastEvent?: string; lastHint?: string; lastOpen?: string; lastSave?: string; pending: number; replayed: number };
}
export interface Records extends Page { records: Entry[]; omitted: number }
export const kinds = ['decision', 'principle', 'experience', 'procedure', 'fact', 'preference', 'hypothesis',
  'requirement', 'failure', 'measurement', 'question', 'discovery', 'correction'];
export const short = (id: string) => id.slice(0, 9);
export const time = (date?: string) => date ? new Date(date).toLocaleString() : 'Not observed';
export const accepted = (r: Entry) => r.active && r.reviewStatus === 'accepted';
export const byline = (r: Entry) => [
  r.author,
  new Date(r.created).valueOf() ? time(r.created) : undefined,
  r.active ? r.reviewStatus : r.reviewStatus === 'accepted' ? 'superseded' : r.reviewStatus ?? 'superseded',
].filter(Boolean).join(' · ');

// Suppress stale data immediately when the folder or request changes, including delayed responses.
export function useQuery<T>(path: string, payload?: object, revision = 0): {data?: T; error?: string} {
  const body = JSON.stringify(payload);
  const key = JSON.stringify([path, body, revision]);
  const [state, setState] = useState<{key: string; data?: T; error?: string}>();
  useEffect(() => {
    const ctl = new AbortController();
    void request<T>(path, {method: body === undefined ? 'GET' : 'POST', body, signal: ctl.signal, cache: 'no-store'})
      .then(data => { if (!ctl.signal.aborted) setState({key, data}); })
      .catch(e => { if (!ctl.signal.aborted) setState({key, error: errorMessage(e)}); });
    return () => ctl.abort();
  }, [path, body, key]);
  return key === state?.key ? state : {};
}
