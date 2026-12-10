import { CircleCheck, X } from "lucide-react";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useDialogLayer } from "../components/DialogLayerDefinition";
import { PopUpContext, popUpDurationMs, type PopUpContextValue } from "./PopUpContextDefinition";

interface PopUp {
  id: number;
  message: string;
}

/**
 * Holds the success pop-ups of the private pages and shows them after the page and its dialogs.
 * It lives inside the session content, so the session check hides the pop-ups with the rest of
 * the private content, and leaving the private pages (sign-out or any session loss) removes them.
 */
export function PopUpProvider({ children }: { children: ReactNode }) {
  const [popUps, setPopUps] = useState<PopUp[]>([]);
  const nextId = useRef(0);
  const region = useRef<HTMLDivElement>(null);
  const topDialogInitialFocus = useDialogLayer()?.topDialogInitialFocus;
  // The element that last had focus outside the pop-ups; a ✕ that took focus gives it back.
  const focusBeforePopUps = useRef<HTMLElement | null>(null);

  useEffect(() => {
    const onFocusIn = (event: FocusEvent) => {
      if (event.target instanceof HTMLElement && !region.current?.contains(event.target)) {
        focusBeforePopUps.current = event.target;
      }
    };
    document.addEventListener("focusin", onFocusIn);
    return () => document.removeEventListener("focusin", onFocusIn);
  }, []);

  const show = useCallback((message: string) => {
    nextId.current += 1;
    const id = nextId.current;
    // Newest first, so the newest is on top of the stack.
    setPopUps((current) => [{ id, message }, ...current]);
  }, []);

  const remove = useCallback((id: number) => {
    setPopUps((current) => current.filter((popUp) => popUp.id !== id));
  }, []);

  // A mouse click on ✕ focuses it in most browsers; removing it would then drop focus to the
  // page, also out of an open dialog. Focus goes back to where it was, or into the open dialog.
  const close = useCallback((id: number) => {
    const active = document.activeElement;
    const hadFocus = active !== null && region.current?.contains(active) === true;
    remove(id);
    if (!hadFocus) {
      return;
    }
    const previous = focusBeforePopUps.current;
    if (previous?.isConnected && previous.closest("[inert]") === null) {
      previous.focus();
    } else {
      topDialogInitialFocus?.()?.focus();
    }
  }, [remove, topDialogInitialFocus]);

  const value = useMemo<PopUpContextValue>(() => ({ show }), [show]);

  return (
    <PopUpContext.Provider value={value}>
      {children}
      {/* Always present, so that screen readers announce each pop-up added to it, and only it. */}
      <div ref={region} className="pop-ups" role="status" aria-atomic="false">
        {popUps.map((popUp) => (
          <PopUpItem key={popUp.id} popUp={popUp} onExpire={remove} onClose={close} />
        ))}
      </div>
    </PopUpContext.Provider>
  );
}

/**
 * One pop-up. Its timer pauses while the pointer is over it or its ✕ has focus, and then
 * continues with the time that was left.
 */
function PopUpItem({
  popUp,
  onExpire,
  onClose,
}: {
  popUp: PopUp;
  onExpire: (id: number) => void;
  onClose: (id: number) => void;
}) {
  const [hovered, setHovered] = useState(false);
  const [closeFocused, setCloseFocused] = useState(false);
  const remainingMs = useRef(popUpDurationMs);
  const paused = hovered || closeFocused;
  const { id } = popUp;

  useEffect(() => {
    if (paused) {
      return undefined;
    }
    const startedAt = Date.now();
    const timer = setTimeout(() => onExpire(id), remainingMs.current);
    return () => {
      clearTimeout(timer);
      remainingMs.current = Math.max(0, remainingMs.current - (Date.now() - startedAt));
    };
  }, [id, onExpire, paused]);

  return (
    <div
      className="pop-up"
      onPointerEnter={() => setHovered(true)}
      onPointerLeave={() => setHovered(false)}
    >
      <CircleCheck className="pop-up__icon" aria-hidden="true" />
      <p className="pop-up__text">{popUp.message}</p>
      <button
        type="button"
        className="ghost icon-button pop-up__close"
        aria-label="Zatvori"
        onFocus={() => setCloseFocused(true)}
        onBlur={() => setCloseFocused(false)}
        onClick={() => onClose(id)}
      >
        <X aria-hidden="true" />
      </button>
    </div>
  );
}
