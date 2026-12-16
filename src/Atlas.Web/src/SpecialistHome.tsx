import { useCallback, useEffect, useRef, useState } from 'react';
import { Activity as Pulse, ArrowUp, ChevronRight, FolderGit2, History, LoaderCircle, MessageCircle, Plus, Settings2, Square, Waypoints } from 'lucide-react';
import ReactMarkdown from 'react-markdown';
import remarkGfm from 'remark-gfm';
import { errorMessage } from './api';
import { AtlasMark } from './Dialogs';
import { GlobalSettings } from './GlobalSettings';
import { active, label, libraryApi } from './specialistApi';
import type { Activity, Library, Prompt, Snapshot, Turn } from './specialistApi';
import ProjectTimeline from './ProjectTimeline';
import SpecialistBrowser from './SpecialistBrowser';

type View = 'Projects' | 'Chat' | 'Specialists' | 'Activity';
const navigation = [['Chat', MessageCircle], ['Projects', FolderGit2], ['Specialists', Waypoints], ['Activity', Pulse]] as const;

export default function SpecialistHome() {
  const [subject, setSubject] = useState('');
  const [library, setLibrary] = useState<Library>();
  const [view, setView] = useState<View>(/[?&](auth=|connect=chatgpt)/.test(window.location.search) ? 'Chat' : 'Projects');
  const [selected, setSelected] = useState('');
  const [activity, setActivity] = useState<Activity[]>([]);
  const [offset, setOffset] = useState(0);
  const [settings, setSettings] = useState(false);
  const [connectChatGpt, setConnectChatGpt] = useState(false);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [turns, setTurns] = useState<Turn[]>([]);
  const [pin, setPin] = useState<Snapshot>();
  const [draft, setDraft] = useState('');
  const [mode, setMode] = useState('auto');
  const [busy, setBusy] = useState(false);
  const [retry, setRetry] = useState<Prompt>();
  const [hasOlder, setHasOlder] = useState(false);
  const input = useRef<HTMLTextAreaElement>(null);
  const bottom = useRef<HTMLDivElement>(null);
  const last = turns.at(-1);
  const waiting = active(last);
  const agentSession = last && last.actor !== 'owner';
  const refresh = useCallback(async () => {
    const [data, events] = await Promise.all([libraryApi.read(), libraryApi.activity(offset)]);
    setLibrary(data);
    setActivity(events);
  }, [offset]);
  useEffect(() => {
    if (view === 'Projects') return;
    void refresh().catch(e => setError(errorMessage(e)));
    const timer = setInterval(() => {
      if (!document.hidden) void refresh().catch(e => setError(errorMessage(e)));
    }, view === 'Activity' ? 2000 : 12000);
    return () => clearInterval(timer);
  }, [refresh, view]);
  useEffect(() => {
    if (!last || !waiting) return;
    let disposed = false;
    let timer: number;
    async function poll(session: string) {
      try {
        const page = await libraryApi.session(session);
        if (disposed) return;
        setTurns(old => [...old.slice(0, Math.max(0, old.length - page.length)), ...page]);
        if (!active(page.at(-1))) { await refresh(); return; }
      } catch (e) { if (!disposed) setError(errorMessage(e)); }
      if (!disposed) timer = window.setTimeout(() => void poll(session), 650);
    }
    void poll(last.sessionId);
    return () => { disposed = true; clearTimeout(timer); };
  }, [last?.sessionId, waiting, refresh]);
  useEffect(() => { bottom.current?.scrollIntoView({block: 'nearest'}); }, [last?.id, last?.status, view]);

  function start(snapshot?: Snapshot) {
    setPin(snapshot); setTurns([]); setHasOlder(false); setDraft(''); setSubject('');
    setMode(snapshot ? 'ask' : 'auto'); setError(''); setRetry(undefined); setView('Chat');
    requestAnimationFrame(() => input.current?.focus());
  }
  function inspect(id: string) { setSelected(id); setView('Specialists'); }
  async function run(action: () => Promise<void>) {
    setBusy(true); setError('');
    try { await action(); } catch (e) { setError(errorMessage(e)); } finally { setBusy(false); }
  }
  async function openSession(id: string) {
    const page = await libraryApi.session(id);
    const pinned = page[0]?.plan.pins[0];
    start(pinned ? (await libraryApi.inspect(pinned)).snapshot : undefined);
    setTurns(page); setHasOlder(page.length === 20);
  }
  function send() {
    if (!draft.trim() || waiting || busy || agentSession) return;
    const request: Prompt = {text: draft.trim(), mode, idempotencyKey: retry?.idempotencyKey ?? crypto.randomUUID(),
      sessionId: last?.sessionId, pins: !last && pin ? [pin.id] : undefined,
      specialist: mode === 'remember' && !pin && subject.trim() ? subject.trim() : undefined};
    void run(async () => {
      setRetry(request);
      const accepted = await libraryApi.send(request);
      setRetry(undefined); setDraft(''); setSubject(''); setMode(pin ? 'ask' : 'auto');
      setTurns(old => [...old, accepted]);
      await refresh();
    });
  }
  async function showSettings() {
    setSettings(true);
  }
  useEffect(() => {
    const url = new URL(window.location.href);
    const auth = url.searchParams.get('auth');
    if (url.searchParams.get('connect') === 'chatgpt') {
      // Begin OAuth only on an explicit click in the browser that will receive the callback cookie.
      url.searchParams.delete('connect');
      window.history.replaceState({}, '', url);
      setConnectChatGpt(true);
      void run(showSettings);
      return;
    }
    if (!auth) return;
    setConnectChatGpt(true);
    setNotice(auth === 'connected' ? 'ChatGPT connected. Choose a model in Settings.' : 'Could not sign in. Check your provider settings.');
    url.searchParams.delete('auth');
    url.searchParams.delete('detail');
    window.history.replaceState({}, '', url);
    void run(showSettings);
  }, []);
  function cancel(id: string) {
    void run(async () => {
      const stopped = await libraryApi.cancel(id);
      setTurns(old => old.map(t => t.id === id ? stopped : t));
      await refresh();
    });
  }
  const sample = library?.specialists.find(h => !h.catalog.archived);
  const demo = library?.provider.mode === 'demo';
  const recent = activity.filter((row, index) => activity.findIndex(t => t.sessionId === row.sessionId) === index).slice(0, 9);
  if (view === 'Projects') return <ProjectTimeline research={() => setView('Chat')}/>;
  return <div className="library-shell">
    <aside className="sp-rail">
      <div className="sp-brand"><AtlasMark/> ATLAS</div>
      <button className="button primary" onClick={() => start()} disabled={busy}><Plus size={17}/>New chat</button>
      <nav aria-label="Atlas">{navigation.map(([tab, Icon]) =>
        <button key={tab} aria-current={view === tab ? 'page' : undefined} onClick={() => setView(tab)}><Icon size={17}/>{tab}</button>)}</nav>
      <div className="sp-recent">{recent.length > 0 && <h3>Recent chats</h3>}{recent.map(row =>
        <button key={row.id} title={row.text} disabled={busy} onClick={() => void run(() => openSession(row.sessionId))}>
          {active(row) ? <LoaderCircle size={14} className="spin"/> : <History size={14}/>}<span>{row.text}</span>
        </button>)}</div>
      <div className="sp-links">
        <button disabled={busy} onClick={() => void run(showSettings)}><Settings2 size={17}/>Settings</button>
      </div>
    </aside>
    <main className="sp-main">
      <header className="sp-toolbar"><strong>{view}</strong>
        <button onClick={() => void run(showSettings)}>{demo ? 'Demo · local only' : library?.provider.label}<ChevronRight size={14}/></button>
      </header>
      {notice && <div role="status" className="sp-note">{notice} <button onClick={() => setNotice('')}>Dismiss</button></div>}
      {error && <div role="alert" className="inline-error">{error} <button onClick={() => setError('')}>Dismiss</button></div>}
      {view === 'Chat' && <div className={'sp-chat' + (!turns.length ? ' sp-empty' : '')}>
        {!turns.length ? <div className="sp-welcome">
          <AtlasMark/><h1>{pin ? label(pin) : 'What would you like to explore?'}</h1>
          <p>{pin ? 'Independent chat with this snapshot. Questions leave the specialist unchanged.' :
            demo && !sample ? 'Save your first observation here or connect a provider for answers and research.' :
            'ATLAS finds relevant expertise as you work. Ask a question or share a discovery.'}</p>
        </div> : <div className="sp-scroll"><div className="sp-thread">
          {hasOlder && last && <button className="button secondary" disabled={busy} onClick={() => void run(async () => {
            const earlier = await libraryApi.session(last.sessionId, turns.length);
            setTurns(old => [...earlier, ...old]); setHasOlder(earlier.length === 20);
          })}>Earlier turns</button>}
          {turns.map(t => <article key={t.id} className="sp-turn">
            <p className="sp-user">{t.plan.text}</p>
            <div className="sp-meta"><AtlasMark small/>Atlas · {t.plan.mode} · {t.status}
              {t.plan.provider === 'demo' && ' · simulated'}{t.plan.decision && ' · ' + t.plan.decision}
              {t.plan.target && ' · ' + t.plan.target}</div>
            {active(t) && <p role="status">{t.progress || 'Preparing context…'}</p>}
            {t.error && <p role="alert">{t.error}</p>}
            {t.result && <div className="sp-answer"><ReactMarkdown remarkPlugins={[remarkGfm]} skipHtml
              components={{img: () => null, a: ({href, children}) => <a href={href} target="_blank" rel="noreferrer">{children}</a>}}>{t.result.answer}</ReactMarkdown></div>}
            <div className="sp-actions">
              {t.offerResearch && t === last && library?.policy.enabled && !agentSession &&
                <button className="sp-chip" onClick={() => {
                  setDraft(t.plan.text); setMode('learn'); setRetry(undefined); input.current?.focus();
                }}>Review as a research request</button>}
              {t.plan.mode === 'remember' && !t.plan.target && t.result && !t.result.published && !agentSession &&
                <button className="sp-chip" onClick={() => {setDraft(t.plan.text);setMode('remember');setRetry(undefined);input.current?.focus();}}>Choose a specialist</button>}
              {t.plan.basis.map(id => <button key={id} className="sp-chip" onClick={() => inspect(id)}>
                {t.context?.evidenceSnapshotIds.includes(id) ? 'Used' : 'Selected'} {library?.specialists.find(s => s.current === id)?.name || id.slice(0, 9)}
              </button>)}
              {(t.result?.changes ?? (t.result?.published ? [t.result.published] : [])).map(change =>
                <button key={change.id} className="sp-chip saved" onClick={() => inspect(change.id)}>Saved {label(change)} <ChevronRight size={14}/></button>)}
            </div>
            <TurnDetails turn={t} inspect={inspect}/>
          </article>)}
          <div ref={bottom}/>
        </div></div>}
        {agentSession ? <p className="sp-note">Agent session · read only</p> :
          <div className="sp-compose">
            {pin && <button className="sp-chip" onClick={() => inspect(pin.id)}>Pinned · {label(pin)}</button>}
            <form onSubmit={e => { e.preventDefault(); send(); }}>
              <textarea ref={input} aria-label="Message Atlas" rows={3} maxLength={8000} placeholder="Ask ATLAS anything…"
                value={draft} disabled={busy} onChange={e => { setDraft(e.target.value); setRetry(undefined); }}
                onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) { e.preventDefault(); send(); } }}/>
              <div className="sp-actions">
                <select aria-label="Message action" value={mode} disabled={busy} onChange={e => {setMode(e.target.value); setRetry(undefined);}}>
                  {!pin && <option value="auto">Automatic</option>}<option value="ask">Ask only</option>
                  <option value="learn">Research &amp; save</option><option value="remember">Remember</option>
                </select>
                {mode === 'remember' && !pin && <>
                  <input list="subjects" aria-label="Specialist name" placeholder="Choose or name a specialist" value={subject}
                    maxLength={160} onChange={e => {setSubject(e.target.value);setRetry(undefined);}}/>
                  <datalist id="subjects">{library?.specialists.filter(s => !s.catalog.archived).map(s => <option key={s.specialistId} value={s.name}/>)}</datalist>
                </>}
                {waiting && last ? <button type="button" className="button secondary" onClick={() => cancel(last.id)}><Square size={14}/>Stop</button> :
                  <button type="submit" className="button primary" disabled={busy || !draft.trim()} aria-label="Send message">{retry ? 'Retry' : <ArrowUp size={18}/>}</button>}
              </div>
            </form>
            <small>{mode === 'auto' ? (library?.policy.enabled === false ? 'Learning is off. Change it in Settings → Data.' :
              demo ? 'Local lookup only. You can save and revisit knowledge without a provider.' :
              'Ask naturally. Clear research requests can search the web and save findings. Questions keep knowledge unchanged.') :
              mode === 'ask' ? 'Discussion only. No web research or knowledge updates.' :
              mode === 'learn' ? 'One investigation, up to 3 minutes. ATLAS routes supported findings.' : 'Save a first-hand observation. Choose an existing specialist or give new expertise a name.'}</small>
            {!turns.length && !pin && mode === 'auto' && <div className="sp-examples">
              {sample && <button className="sp-chip" onClick={() => {
                setDraft('What have we learned about ' + sample.name + '?'); setRetry(undefined); input.current?.focus();
              }}>Recall {sample.name}</button>}
              <button className="sp-chip" onClick={() => {
                setMode('remember'); setRetry(undefined); input.current?.focus();
              }}>Save an observation</button>
              {demo && <button className="sp-chip" onClick={() => void run(showSettings)}>Connect a provider</button>}
            </div>}
          </div>}
      </div>}
      {view === 'Specialists' && library && <SpecialistBrowser heads={library.specialists}
        selected={selected} inspect={inspect} start={start} refresh={refresh}/>}
      {view === 'Activity' && <div className="sp-scroll"><div className="sp-page">
        <h1>Activity</h1><p>Open a session to review the answer, evidence and usage.</p>
        {!activity.length && <p>No executions yet.</p>}
        {activity.map(row => <div key={row.id} className="sp-event">
          <button disabled={busy} onClick={() => void run(() => openSession(row.sessionId))}>
            <small>{new Date(row.created).toLocaleString()} · {row.mode} · {row.status} {row.decision && " · " + row.decision} {row.changed ? " · " + row.changed + " saved" : ""}</small>
            <strong>{row.text}</strong>{row.error && <small>{row.error}</small>}
            {row.knowledge && <small>{knowledgeSummary(row.knowledge)}</small>}
          </button>
          {row.snapshotId && <button className="sp-chip" onClick={() => inspect(row.snapshotId!)}>View revision</button>}
          {active(row) && <button className="button secondary" onClick={() => cancel(row.id)}>Stop</button>}
        </div>)}
        <div className="sp-actions">
          {offset > 0 && <button className="button secondary" onClick={() => setOffset(offset - 50)}>Newer</button>}
          {activity.length === 50 && <button className="button secondary" onClick={() => setOffset(offset + 50)}>Older</button>}
        </div>
      </div></div>}
    </main>
    {settings && library && <GlobalSettings library={library} connectChatGpt={connectChatGpt}
      onClose={() => {setSettings(false);setConnectChatGpt(false);}} onSaved={refresh}/>}
  </div>;
}

function knowledgeSummary(change: NonNullable<Turn['knowledge']>) {
  const counts = [[change.added, 'added'], [change.supported, 'with new evidence'], [change.refined, 'refined'],
    [change.superseded, 'superseded'], [change.unchanged, 'unchanged']];
  return counts.filter(([count]) => count).map(([count,label]) => count + ' ' + label).join(' · ') || 'No knowledge changes';
}

function countLabel(count: number, singular: string) {
  return count + ' ' + singular + (count === 1 ? '' : 's');
}

function TurnDetails({turn, inspect}: {turn: Turn; inspect: (id: string) => void}) {
  const {context, knowledge, plan} = turn;
  const usage = turn.usage ?? turn.result?.usage;
  if (!context && !usage && !knowledge) return null;
  const activity = plan.mode === 'ask' ? 'Discussion' : plan.mode === 'remember' ? 'Observation' :
    plan.provider === 'demo' ? 'Demo · no search' : usage?.searchCalls ? 'Web research' : 'Research request';
  return <details className="sp-diagnostics">
    <summary>{activity}{knowledge && ' · ' + knowledgeSummary(knowledge)} · Turn details</summary>
    {context && <>
      <p>Local context · {countLabel(context.historyTokens, 'estimated conversation token')} · {countLabel(context.evidenceTokens, 'estimated evidence token')}</p>
      {context.excerpted && <p>The previous exchange was excerpted. The full answer remains in this chat.</p>}
      {context.earlierTurnsOmitted > 0 && <p>{countLabel(context.earlierTurnsOmitted, 'earlier turn')} omitted</p>}
      <p>{countLabel(plan.basis.length, 'selected snapshot')} · {countLabel(context.artifactIds.length, 'record')} used
        {context.additionalRecords > 0 && ' including ' + context.additionalRecords + ' retrieved in a second pass'}
        {' · '}{countLabel(context.omittedCount, 'record')} omitted{context.traversalLimited && ' · History scan limit reached'}</p>
      {context.evidenceSnapshotIds.map(id => <button key={id} className="sp-chip" onClick={() => inspect(id)}>
        View evidence · {id.slice(0, 10)}
      </button>)}
      {plan.basis.length > 0 && <details>
        <summary>Snapshot and record IDs</summary>
        <p>Selected snapshots</p><code>{plan.basis.join('\n')}</code>
        <p>Evidence snapshots</p><code>{context.evidenceSnapshotIds.join('\n') || 'None'}</code>
        <p>Selected records</p><code>{context.artifactIds.join('\n') || 'None'}</code>
        {context.omitted.length > 0 && <><p>Omitted records · first {context.omitted.length}</p><code>{context.omitted.join('\n')}</code></>}
      </details>}
    </>}
    {usage && <>
      <p>{plan.model} · Provider reported {usage.inputTokens ?? 'unknown'} input tokens and {usage.outputTokens ?? 'unknown'} output tokens
        {' · '}Observed web searches {usage.searchCalls ?? 'unknown'}</p>
      <p>Local estimates cover history and saved evidence only. Provider totals can include instructions, tools and other input.</p>
    </>}
  </details>;
}
