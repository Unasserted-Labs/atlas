import { request } from './api';
import type { ProviderInfo } from './types';

export interface Policy { enabled: boolean; routineReports: boolean }
export interface Catalog { name: string; archived: boolean; parentId?: string | null; related?: string[] }
export interface Specialist {
  project?: string | null;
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
      evidenceStatus: string; supersedes?: string; contradicts?: string; version: number;
      code?: {repository: string; revision: string; tests: string}
    }}}[];
    added: {
      kind: string; text: string; provenance: string; limitations: string;
      findings: {text: string; confidence: string; sourceIndexes: number[]; kind?: string; originalId?: string}[];
      sources: {title: string; url: string; excerpt: string; originalId?: string; origin?: string}[];
    };
  };
}
export interface Inspection {snapshot: Snapshot; specialist: Specialist; related: string[]; history: string[]; earlier: {id: string; version: number; kind: string; excerpt: string}[]}
export interface Library { policy: Policy; specialists: Specialist[]; provider: ProviderInfo }
export interface Activity {
  id: string; sessionId: string; actor: string; created: string; status: string;
  text: string; mode: string; decision?: string; changed?: number; snapshotId?: string; error?: string;
}
export interface Turn {
  id: string; sessionId: string; actor: string; created: string; status: string;
  plan: { text: string; decision?: string; target?: string; mode: string; pins: string[]; basis: string[]; provider: string; model: string };
  result?: {answer: string; published?: Snapshot; changes?: Snapshot[]; usage?: {inputTokens?: number; outputTokens?: number; searchCalls?: number}};
  error?: string; progress?: string;
}
export interface Package { estimatedTokens: number; omitted: string[]; task: string; evidence: string; guidance: string; limitations: string; artifactIds: string[]; evidenceSnapshotIds: string[]; snapshotIds: string[]; truncated: boolean }
export interface Prompt {project?: string; lessons?: {kind: string; text: string; supersedes: string}[]; text: string; idempotencyKey: string; sessionId?: string; mode: string; pins?: string[]; specialist?: string}
const get = <T>(path: string) => request<T>('/library' + path);
const post = <T>(path: string, body: unknown, workspace?: string) =>
  request<T>('/library' + path, {method: 'POST', body: JSON.stringify(body)}, workspace);
export const scopeQuery = (project?: string) => project ? '?project=' + encodeURIComponent(project) : '';
export const libraryApi = {
  policy: (policy: Policy, project?: string) => post<Policy>('/policy' + scopeQuery(project), policy),
  organize: (id: string, entry: Catalog, project?: string) => post<Catalog>('/catalog/' + id + scopeQuery(project), entry),
  read: (project?: string) => get<Library>(scopeQuery(project)),
  inspect: (id: string, project?: string) => get<Inspection>('/snapshot/' + encodeURIComponent(id) + scopeQuery(project)),
  context: (task: string, pins: string[], project?: string) => post<Package>('/context', {task, pins, project}),
  activity: (offset = 0, project?: string) => get<Activity[]>('/activity?offset=' + offset + (project ? '&project=' + encodeURIComponent(project) : '')),
  session: (id: string, offset = 0) => get<Turn[]>('/sessions/' + encodeURIComponent(id) + '?offset=' + offset),
  send: (request: Prompt) => post<Turn>('/turns', request),
  cancel: (id: string) => post<Turn>('/turns/' + id + '/cancel', {}),
  importTopic: (id: string, workspace: string) => post<Snapshot>('/import/' + id, {}, workspace),
};
export const active = (turn?: {status: string}) => turn?.status === 'queued' || turn?.status === 'running';
export const label = (snapshot: Snapshot) => snapshot.revision.name + ' · v' + snapshot.revision.version;
