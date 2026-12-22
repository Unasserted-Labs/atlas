import { useEffect, useState } from 'react';
import { request, errorMessage } from './api';
import type { Entry, Specialist, Commit, History, Page } from './projectApi';

export interface Topic extends Specialist { aliases: string[]; paths: string[] }
export interface Snapshot { records: Entry[]; topics: Topic[] }
type Slice = Page & { records: Entry[]; topics?: Topic[] };

// Keep each page on the same immutable checkpoint, even if Codex writes during a read.
function usePages<T>(path: string, pin: string, load: (path: string, pin: string, signal: AbortSignal) => Promise<T>): {data?: T; error?: string} {
  const [state, set] = useState<{key: string; data?: T; error?: string}>();
  const key = path + ':' + pin;
  useEffect(() => {
    const ctl = new AbortController();
    load(path, pin, ctl.signal).then(data => {
      if (!ctl.signal.aborted) set({key, data});
    }).catch(e => {if (!ctl.signal.aborted) set({key, error: errorMessage(e)});});
    return () => ctl.abort();
  }, [key, path, pin, load]);
  return state?.key === key ? state : {};
}

async function* pages<T extends Page>(path: string, pin: string, signal: AbortSignal) {
  let offset = 0;
  while (!signal.aborted && pin !== 'empty') {
    const page = await request<T>(path, {signal, method:'POST', body: JSON.stringify({pin, offset, limit:50})});
    if (page.head !== pin || (page.nextOffset != null && page.nextOffset <= offset)) throw new Error('Invalid checkpoint page.');
    yield page;
    if (page.nextOffset == null) break;
    offset = page.nextOffset;
  }
}

async function snapshot(path: string, pin: string, signal: AbortSignal) {
  const result: Snapshot = {records: [], topics: []};
  for await (const page of pages<Slice>(path, pin, signal)) {
    result.records.push(...page.records);
    if (page.topics) result.topics = page.topics;
  }
  return result;
}

async function history(path: string, pin: string, signal: AbortSignal) {
  const commits: Commit[] = [];
  for await (const page of pages<History>(path, pin, signal)) commits.push(...page.commits);
  return commits;
}

export const useSnapshot = (base: string, pin: string) => usePages(base + '/snapshot', pin, snapshot);
export const useHistory = (base: string, pin: string) => usePages(base + '/history', pin, history);
export const clip = (s: string, n = 42) => s.length > n ? s.slice(0,n).trimEnd() + '…' : s;
export const unique = (items: Entry[]) => [...new Map(items.map(r => [r.id,r])).values()];
