import React from 'react';
import ReactDOM from 'react-dom/client';
import Projects from './Projects';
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
  const [legacy, setLegacy] = React.useState(location.search === '?legacy=1');
  const [ready, setReady] = React.useState(false);
  const desktop = useDesktop(ready);
  const loaded = React.useCallback(() => setReady(true), []);

  function switchView() {
    // Keep the same document and FRAME bridge when leaving a private library.
    history.replaceState(null, '', location.pathname + (legacy ? '' : '?legacy=1'));
    setLegacy(!legacy);
  }

  return legacy
    ? <Projects {...{desktop, loaded}} back={switchView}/>
    : <Folders {...{desktop, loaded}} legacy={switchView}/>;
}

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>{location.search === '?focus=repair' ? <FocusWindow/> : <Application/>}</React.StrictMode>
);
