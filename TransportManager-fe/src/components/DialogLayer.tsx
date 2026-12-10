import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { DialogLayerContext, useDialogLayer, type DialogLayerValue, type DialogRegistration } from "./DialogLayerDefinition";

/**
 * Keeps track of the open user-management dialogs and of the session UI that must stay usable
 * above them. It sits above the routes, so that a dialog whose state lives there (the one-time
 * password) still renders into the current screen's layer.
 */
export function DialogLayerProvider({ children }: { children: ReactNode }) {
  const [host, setHost] = useState<HTMLElement | null>(null);
  const [openCount, setOpenCount] = useState(0);
  const dialogs = useRef<DialogRegistration[]>([]);
  const companionElements = useRef<HTMLElement[]>([]);
  // Focus can move to the opener only once the page under the dialogs is no longer inert, so the
  // request is carried out in an effect after the commit that removed `inert`.
  const [focusRequest, setFocusRequest] = useState<{ target: HTMLElement | null } | null>(null);

  const topDialog = () => dialogs.current.at(-1) ?? null;

  const registerDialog = useCallback((dialog: DialogRegistration) => {
    dialogs.current = [...dialogs.current, dialog];
    setOpenCount((count) => count + 1);
    return () => {
      dialogs.current = dialogs.current.filter((candidate) => candidate !== dialog);
      setOpenCount((count) => count - 1);
      setFocusRequest({ target: dialog.opener });
    };
  }, []);

  useEffect(() => {
    if (focusRequest === null) {
      return;
    }
    const { target } = focusRequest;
    if (target?.isConnected && target.closest("[inert]") === null) {
      target.focus();
    } else {
      dialogs.current.at(-1)?.lastFocused()?.focus();
    }
  }, [focusRequest]);

  // The page behind an open dialog does not scroll (docs/DESIGN.md, "Dialog button row and page
  // scroll"); the class on the root element stops it, and the styles keep the page from shifting.
  const dialogOpen = openCount > 0;
  useEffect(() => {
    if (!dialogOpen) {
      return undefined;
    }
    document.documentElement.classList.add("dialog-open");
    return () => document.documentElement.classList.remove("dialog-open");
  }, [dialogOpen]);

  const companionRef = useCallback((element: HTMLElement | null) => {
    if (element === null) {
      return undefined;
    }
    companionElements.current = [...companionElements.current, element];
    // Removing a focused element does not reliably fire blur, so focus is tracked while it lives.
    let hadFocus = element.contains(document.activeElement);
    const onFocusIn = () => {
      hadFocus = true;
    };
    const onFocusOut = (event: FocusEvent) => {
      if (!(event.relatedTarget instanceof Node && element.contains(event.relatedTarget))) {
        hadFocus = false;
      }
    };
    element.addEventListener("focusin", onFocusIn);
    element.addEventListener("focusout", onFocusOut);
    return () => {
      element.removeEventListener("focusin", onFocusIn);
      element.removeEventListener("focusout", onFocusOut);
      companionElements.current = companionElements.current.filter((candidate) => candidate !== element);
      if (!hadFocus) {
        return;
      }
      // The element is removed after its ref is detached; check where focus ended up then.
      queueMicrotask(() => {
        const active = document.activeElement;
        const lost = active === null || active === document.body || !active.isConnected || element.contains(active);
        if (lost) {
          topDialog()?.lastFocused()?.focus();
        }
      });
    };
  }, []);

  const value = useMemo<DialogLayerValue>(
    () => ({
      host,
      dialogOpen,
      setHost,
      registerDialog,
      isTopDialog: (element) => topDialog()?.element === element,
      topDialogInitialFocus: () => topDialog()?.initialFocus() ?? null,
      companionRef,
      companions: () => companionElements.current,
    }),
    [host, dialogOpen, registerDialog, companionRef],
  );

  return <DialogLayerContext.Provider value={value}>{children}</DialogLayerContext.Provider>;
}

/**
 * The page content and, after it, the host that dialogs render into. Only the page becomes
 * inert while a dialog is open; both stay inside whatever wraps them (the session content).
 */
export function DialogUnderlay({ children }: { children: ReactNode }) {
  const layer = useDialogLayer();
  const dialogOpen = layer?.dialogOpen ?? false;
  return (
    <>
      <div className="dialog-underlay" inert={dialogOpen} aria-hidden={dialogOpen || undefined}>
        {children}
      </div>
      <div className="dialog-layer" ref={layer?.setHost} />
    </>
  );
}
