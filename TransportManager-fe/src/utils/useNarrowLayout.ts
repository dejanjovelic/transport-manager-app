import { useSyncExternalStore } from "react";
import { flushSync } from "react-dom";
import { narrowLayoutQuery } from "./narrowLayout";

// Whether the page is being printed. Edge and Firefox still report the screen query as matching
// when printing starts, so printing is tracked from its own events: a printed list is always a
// table, also from a narrow window.
let printing = false;

function subscribe(onChange: () => void) {
  const query = typeof window.matchMedia === "function" ? window.matchMedia(narrowLayoutQuery) : null;
  // The browser takes its print snapshot right after the beforeprint handlers, so the table must
  // be in the DOM before this handler returns, not after React's next scheduled render.
  const onBeforePrint = () => {
    printing = true;
    flushSync(onChange);
  };
  const onAfterPrint = () => {
    printing = false;
    onChange();
  };
  query?.addEventListener("change", onChange);
  window.addEventListener("beforeprint", onBeforePrint);
  window.addEventListener("afterprint", onAfterPrint);
  return () => {
    query?.removeEventListener("change", onChange);
    window.removeEventListener("beforeprint", onBeforePrint);
    window.removeEventListener("afterprint", onAfterPrint);
  };
}

function isNarrow() {
  return !printing && typeof window.matchMedia === "function" && window.matchMedia(narrowLayoutQuery).matches;
}

/**
 * Whether the screen uses the narrow layout (860 px or less). It is read synchronously on the
 * first render, so a narrow screen never shows the wide layout for a moment, and it updates when
 * the width crosses the breakpoint. From `beforeprint` until `afterprint` it reports the wide
 * layout, so a printed list is a table.
 */
export function useNarrowLayout(): boolean {
  return useSyncExternalStore(subscribe, isNarrow, () => false);
}
