import React from 'react';
import ReactDOM from 'react-dom/client';
import { Folders } from './Folders';
import { useDesktop } from './Desktop';
import './styles.css';
import './atlas.css';
import './folders.css';
import { FocusWindow } from './Footprints';
import { applyTheme, readTheme } from './theme';
applyTheme(readTheme());
window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => { if (readTheme() === 'system') applyTheme('system'); });

function Application() {
  const [ready, setReady] = React.useState(false);
  const desktop = useDesktop(ready);
  const loaded = React.useCallback(() => setReady(true), []);

  return <Folders {...{desktop, loaded}}/>;
}

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>{location.search === '?focus=repair' ? <FocusWindow/> : <Application/>}</React.StrictMode>
);
