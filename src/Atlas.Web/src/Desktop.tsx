import { useEffect, useRef, useState } from 'react';
import { Ellipsis, ExternalLink } from 'lucide-react';
import { Modal } from './Dialogs';

const controls = [
  ['zoomIn', 'Zoom in', 'Ctrl +'],
  ['zoomOut', 'Zoom out', 'Ctrl −'],
  ['resetZoom', 'Actual size', 'Ctrl 0'],
  ['fullScreen', 'Toggle full screen', 'F11'],
  ['reload', 'Reload window', 'Ctrl R'],
  ['quit', 'Quit ATLAS', 'Ctrl Q'],
] as const;

type Action = typeof controls[number][0];
export interface Desktop {
  readonly ready: boolean;
  call(command: Exclude<Action, 'reload'> | 'openBrowser' | 'chooseFolder' | 'chooseFile' | 'notify' | 'focusTask' | 'closeTask' | 'mounted'): Promise<string | null>;
}

declare global {
  interface Window { frameDesktop?: Desktop }
}

// FRAME can finish loading either before or after React mounts. Plain browsers have no channel.
export function useDesktop(loaded: boolean) {
  const [desktop, setDesktop] = useState<Desktop>();
  const reported = useRef(false);
  useEffect(() => {
    function connect() {
      if (window.frameDesktop?.ready) setDesktop(window.frameDesktop);
    }
    window.addEventListener('frame-ready', connect);
    connect();
    return () => window.removeEventListener('frame-ready', connect);
  }, []);
  useEffect(() => {
    if (!desktop || !loaded || reported.current) return;
    reported.current = true;
    void desktop.call('mounted');
  }, [desktop, loaded]);
  return desktop;
}

function shortcut(e: KeyboardEvent): Action | undefined {
  if (e.altKey || e.isComposing || e.defaultPrevented) return;
  if (!e.ctrlKey && !e.metaKey) {
    if (e.key === 'F11') return 'fullScreen';
    if (e.key === 'F5') return 'reload';
    return;
  }
  switch (e.key.toLowerCase()) {
    case '+': case '=': return 'zoomIn';
    case '-': return 'zoomOut';
    case '0': return 'resetZoom';
    case 'r': return 'reload';
    case 'q': return 'quit';
  }
  // Leave copy, paste, select all, undo and other editing commands with the WebView.
}

function run(desktop: Desktop, action: Action) {
  if (action === 'reload') window.location.reload();
  else void desktop.call(action);
}

export function DesktopControls({desktop}: {desktop: Desktop}) {
  const [show, setShow] = useState(false);
  const [failed, setFailed] = useState(false);
  useEffect(() => {
    function keydown(event: KeyboardEvent) {
      const action = shortcut(event);
      if (!action) return;
      event.preventDefault();
      if (!event.repeat || action === 'zoomIn' || action === 'zoomOut') run(desktop, action);
    }
    window.addEventListener('keydown', keydown);
    return () => window.removeEventListener('keydown', keydown);
  }, [desktop]);
  return <>
    <div className="desktop-controls">
      <button aria-label="Open in browser" title="Open in browser" onClick={async () => setFailed(await desktop.call('openBrowser') !== 'ok')}>
        <ExternalLink size={14}/><span>Open in browser</span>
      </button>
      <button aria-label="Window controls" title="Window controls" onClick={() => setShow(true)}>
        <Ellipsis size={17}/>
      </button>
    </div>
    {failed && <small role="alert">Could not open your browser.</small>}
    {show && <Modal title="Window controls" onClose={() => setShow(false)}>
      <div className="window-actions">
        {controls.map(([action, label, keys]) =>
          <button key={action} onClick={() => run(desktop, action)}>
            {label}<kbd>{keys}</kbd>
          </button>)}
      </div>
    </Modal>}
  </>;
}
