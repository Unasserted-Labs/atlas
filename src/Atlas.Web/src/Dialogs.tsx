import { useEffect, useRef } from 'react';
import type { ReactNode } from 'react';
import { X } from 'lucide-react';

export function Modal({title, children, onClose}: {
  title: string; children: ReactNode; onClose: () => void;
}) {
  const panel = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const dialog = panel.current!;
    dialog.showModal();
    dialog.querySelector<HTMLElement>('[data-autofocus]')?.focus();
    return () => dialog.close();
  }, []);
  return <dialog className="modal" ref={panel} aria-labelledby="modal-title"
    onCancel={event => {event.preventDefault(); onClose();}}>
    <header>
      <h2 id="modal-title">{title}</h2>
      <button className="icon-button" onClick={onClose} aria-label="Close dialog"><X size={20}/></button>
    </header>
    {children}
  </dialog>;
}
