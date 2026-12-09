import { useSyncExternalStore } from "react";

// Which small popup is open in the whole application: a reason bubble or a more-actions menu,
// keyed by its id. At most one is open at a time, so opening one closes any other.
let openPopup: string | null = null;
const listeners = new Set<() => void>();

export function setOpenPopup(id: string | null) {
  if (openPopup !== id) {
    openPopup = id;
    listeners.forEach((listener) => listener());
  }
}

/** Closes the popup `id` if it is the open one; another open popup stays open. */
export function closePopup(id: string) {
  if (openPopup === id) {
    setOpenPopup(null);
  }
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

const getOpenPopup = () => openPopup;

/** Whether the popup `id` is the open one. */
export function useIsOpenPopup(id: string) {
  return useSyncExternalStore(subscribe, getOpenPopup, getOpenPopup) === id;
}
