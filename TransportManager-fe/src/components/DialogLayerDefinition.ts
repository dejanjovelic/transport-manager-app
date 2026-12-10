import { createContext, useContext } from "react";

/** An open dialog as the layer sees it; the last one registered is on top. */
export interface DialogRegistration {
  element: HTMLElement;
  /** The element that had focus when the dialog opened, focused again when it closes. */
  opener: HTMLElement | null;
  /** The dialog control that last had focus, or its first control. */
  lastFocused: () => HTMLElement | null;
  /** Where focus goes when the dialog opens. */
  initialFocus: () => HTMLElement;
}

export interface DialogLayerValue {
  /** Where dialogs are portaled: inside the session content, so the session check hides them. */
  host: HTMLElement | null;
  /** Whether any dialog is open; the page under the dialogs is inert while it is. */
  dialogOpen: boolean;
  setHost: (host: HTMLElement | null) => void;
  /** Registers an open dialog and returns its unregistration. */
  registerDialog: (dialog: DialogRegistration) => () => void;
  isTopDialog: (element: HTMLElement) => boolean;
  /** Where the top dialog puts focus when it opens, or null when no dialog is open. */
  topDialogInitialFocus: () => HTMLElement | null;
  /**
   * A ref callback for session UI whose controls join the top dialog's Tab cycle while it is
   * visible (the session warnings). When it disappears while it had focus, focus goes back to
   * the dialog control that last had it.
   */
  companionRef: (element: HTMLElement | null) => (() => void) | undefined;
  companions: () => HTMLElement[];
}

export const DialogLayerContext = createContext<DialogLayerValue | null>(null);

/** The layer of the current screen, or null where none is rendered (dialogs then render inline). */
export function useDialogLayer() {
  return useContext(DialogLayerContext);
}
