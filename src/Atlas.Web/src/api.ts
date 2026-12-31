import { useEffect, useState } from 'react';

async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const response = await fetch('/api' + path, {...init, headers: {'Content-Type':'application/json', ...init.headers}});
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { detail?: string; title?: string } | null;
    throw new Error(body?.detail || body?.title || `Request failed (${response.status})`);
  }
  if (response.status === 204) return undefined as T;
  return await response.json() as T;
}
export const post = <T>(path: string, body: unknown = {}) => request<T>(path, { method: 'POST', body: JSON.stringify(body) });
export const errorMessage = (error: unknown) => error instanceof Error ? error.message : 'Something went wrong. Please try again.';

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
