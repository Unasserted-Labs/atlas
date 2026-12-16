import { request } from './api';
export interface ProviderInfo {mode: 'openai'|'demo'|'chatgpt'; label: string; detail: string; configured: boolean; model: string}

export interface Policy { enabled: boolean }
export interface Catalog { name: string; archived: boolean; parentId?: string | null; related?: string[] }
export interface Specialist {
  catalog: Catalog;
  specialistId: string;
  name: string;
  version: number;
  current: string;
  parent: string | null;
  parentName?: string;
  parentVersion?: number;
  parentSpecialistId?: string;
  description: string;
}
export interface Snapshot {
  id: string;
  revision: {
    specialistId: string; name: string; version: number; previous: string | null; parent: string | null;
    basis: string[]; parents: string[]; created: string; scope: string; instructions: string; author: string;
    records: {artifactId: string; item: {text: string; kind: string; constraints: string; record?: {
      evidenceStatus: string; change?: string; supersedes?: string; contradicts?: string; version: number;
      code?: {repository: string; revision: string; tests: string; path?: string}
    }}}[];
    added: {
      kind: string; text: string; provenance: string; limitations: string;
      findings: {text: string; confidence: string; sourceIndexes: number[]; kind?: string}[];
      sources: {title: string; url: string; excerpt: string}[];
    };
  };
}
export interface Inspection {snapshot: Snapshot; specialist: Specialist; related: string[]; history: string[]; earlier: {id: string; version: number; kind: string; excerpt: string}[]}
export interface Library { policy: Policy; concurrency: number; timeoutSeconds: number; specialists: Specialist[]; provider: ProviderInfo }
interface Usage {inputTokens?: number; outputTokens?: number; searchCalls?: number}
interface Knowledge {added: number; supported: number; refined: number; superseded: number; unchanged: number}
interface ContextDiagnostics {
  historyTokens: number; excerpted: boolean; earlierTurnsOmitted: number; evidenceTokens: number;
  evidenceSnapshotIds: string[]; artifactIds: string[]; additionalRecords: number;
  omittedCount: number; omitted: string[]; traversalLimited: boolean;
}
export interface Activity {
  knowledge?: Knowledge; usage?: Usage;
  id: string; sessionId: string; actor: string; created: string; status: string;
  text: string; mode: string; decision?: string; changed?: number; snapshotId?: string; error?: string;
}
export interface Turn {
  offerResearch?: boolean; context?: ContextDiagnostics; knowledge?: Knowledge; usage?: Usage;
  id: string; sessionId: string; actor: string; created: string; status: string;
  plan: { text: string; decision?: string; target?: string; mode: string; pins: string[]; basis: string[]; provider: string; model: string };
  result?: {answer: string; published?: Snapshot; changes?: Snapshot[]; usage?: Usage};
  error?: string; progress?: string;
}
export interface Package { estimatedTokens: number; omitted: string[]; task: string; evidence: string; guidance: string; limitations: string; artifactIds: string[]; evidenceSnapshotIds: string[]; snapshotIds: string[]; truncated: boolean }
export interface Prompt {parent?: string; provenance?: string; lessons?: {kind: string; text: string; supersedes: string}[]; text: string; idempotencyKey: string; sessionId?: string; mode: string; pins?: string[]; specialist?: string}
const get = <T>(path: string) => request<T>('/library' + path);
const post = <T>(path: string, body: unknown) =>
  request<T>('/library' + path, {method: 'POST', body: JSON.stringify(body)});
export const libraryApi = {
  policy: (policy: Policy) => post<Policy>('/policy', policy),
  organize: (id: string, entry: Catalog) => post<Catalog>('/catalog/' + id, entry),
  read: () => get<Library>(''),
  inspect: (id: string) => get<Inspection>('/snapshot/' + encodeURIComponent(id)),
  context: (task: string, pins: string[]) => post<Package>('/context', {task, pins}),
  activity: (offset = 0) => get<Activity[]>('/activity?offset=' + offset),
  session: (id: string, offset = 0) => get<Turn[]>('/sessions/' + encodeURIComponent(id) + '?offset=' + offset),
  send: (request: Prompt) => post<Turn>('/turns', request),
  cancel: (id: string) => post<Turn>('/turns/' + id + '/cancel', {}),
};
export const active = (turn?: {status: string}) => turn?.status === 'queued' || turn?.status === 'running';
export const label = (snapshot: Snapshot) => snapshot.revision.name + ' · v' + snapshot.revision.version;
