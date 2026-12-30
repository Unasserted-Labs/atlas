import { useEffect, useState } from 'react';
import { request, errorMessage } from './api';
import type { Entry, Records } from './projectApi';

// A file edit during pagination must never mix records from two versions.
async function recordsAt(path: string, head: string, signal: AbortSignal) {
  const records: Entry[] = [];
  let offset = 0;
  while (!signal.aborted && head !== 'empty') {
    const page = await request<Records>(path, {
      signal, method: 'POST', body: JSON.stringify({pin: head, offset, limit: 50}),
    });
    if (page.head !== head || (page.nextOffset != null && page.nextOffset <= offset))
      throw new Error('The folder changed while loading lessons. Reload to try again.');
    records.push(...page.records);
    if (page.nextOffset == null) break;
    offset = page.nextOffset;
  }
  return {records};
}

export function useSnapshot(base: string, head: string): {data?: {records: Entry[]}; error?: string} {
  const [state, set] = useState<{key: string; data?: {records: Entry[]}; error?: string}>();
  const key = base + ':' + head;
  useEffect(() => {
    const ctl = new AbortController();
    recordsAt(base + '/snapshot', head, ctl.signal)
      .then(data => {if (!ctl.signal.aborted) set({key, data});})
      .catch(e => {if (!ctl.signal.aborted) set({key, error: errorMessage(e)});});
    return () => ctl.abort();
  }, [key, base, head]);
  return state?.key === key ? state : {};
}

export const clip = (s: string, n = 42) => s.length > n ? s.slice(0,n).trimEnd() + '…' : s;
export const unique = (items: Entry[]) => [...new Map(items.map(r => [r.id,r])).values()];
