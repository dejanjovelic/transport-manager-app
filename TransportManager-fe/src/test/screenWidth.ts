import { act } from "@testing-library/react";

/** A typical wide (desktop) and narrow (phone) screen width, in CSS pixels. */
const widths = { wide: 1280, narrow: 390 } as const;

export type ScreenLayout = keyof typeof widths;

type Listener = (event: MediaQueryListEvent) => void;

let width: number = widths.wide;
const queries = new Set<{ query: string; listeners: Set<Listener>; matched: boolean }>();

/**
 * Whether `query` matches the stubbed screen. Supports the queries the application uses: an
 * optional `screen` and a `(max-width: Npx)`. Any other query, including `print`, does not match.
 */
function evaluate(query: string): boolean {
  const maxWidth = /^(?:screen and )?\(max-width:\s*(\d+)px\)$/.exec(query.trim());
  return maxWidth !== null && width <= Number(maxWidth[1]);
}

function matchMedia(query: string): MediaQueryList {
  const entry = { query, listeners: new Set<Listener>(), matched: evaluate(query) };
  queries.add(entry);
  return {
    media: query,
    get matches() {
      return evaluate(query);
    },
    onchange: null,
    addEventListener: (_type: string, listener: Listener) => {
      entry.matched = evaluate(query);
      entry.listeners.add(listener);
    },
    removeEventListener: (_type: string, listener: Listener) => {
      entry.listeners.delete(listener);
    },
    addListener: (listener: Listener) => entry.listeners.add(listener),
    removeListener: (listener: Listener) => entry.listeners.delete(listener),
    dispatchEvent: () => true,
  } as unknown as MediaQueryList;
}

/**
 * Stubs `window.matchMedia` for a wide or a narrow screen. Called before rendering, it sets the
 * screen the page first sees; called later, it changes the width as a resized window or rotated
 * tablet does, and notifies every listener whose query changes its result, inside `act`.
 */
export function setScreen(layout: ScreenLayout) {
  setScreenWidth(widths[layout]);
}

/**
 * Like `setScreen`, with an exact width in CSS pixels, for example on either side of a
 * breakpoint.
 */
export function setScreenWidth(newWidth: number) {
  width = newWidth;
  window.matchMedia = matchMedia;
  const changed = Array.from(queries).filter((entry) => entry.listeners.size > 0 && entry.matched !== evaluate(entry.query));
  if (changed.length === 0) {
    return;
  }
  act(() => {
    for (const entry of changed) {
      entry.matched = evaluate(entry.query);
      const event = { matches: entry.matched, media: entry.query } as MediaQueryListEvent;
      entry.listeners.forEach((listener) => listener(event));
    }
  });
}

/** Forgets the media query lists of the finished test; the shared setup calls it. */
export function resetScreen() {
  queries.clear();
  setScreen("wide");
}
