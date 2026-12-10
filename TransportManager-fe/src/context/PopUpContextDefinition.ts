import { createContext, useContext } from "react";

/** How long a pop-up stays visible, not counting the time it is paused. */
export const popUpDurationMs = 5_000;

export interface PopUpContextValue {
  /**
   * Shows a short success message (docs/DESIGN.md, "Success pop-ups"). It never moves focus and
   * is announced politely; errors are never shown this way.
   */
  show: (message: string) => void;
}

export const PopUpContext = createContext<PopUpContextValue | null>(null);

export function usePopUps(): PopUpContextValue {
  const value = useContext(PopUpContext);
  if (!value) {
    throw new Error("usePopUps must be used inside PopUpProvider.");
  }
  return value;
}
