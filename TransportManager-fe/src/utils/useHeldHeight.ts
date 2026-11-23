import { useLayoutEffect, useRef } from "react";

/**
 * Keeps an element at the height it last had while `holding` is true, so a list area does
 * not shrink and grow again while a new read loads. When `holding` ends (data or a failure
 * arrived), the element takes its natural height again. Before the first measurement there
 * is no height to keep. The style is set in a layout effect, so it applies before paint.
 */
export function useHeldHeight<T extends HTMLElement>(holding: boolean) {
  const ref = useRef<T>(null);
  const lastHeight = useRef<number | undefined>(undefined);

  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) {
      return;
    }
    if (holding) {
      if (lastHeight.current !== undefined) {
        element.style.minHeight = `${lastHeight.current}px`;
      }
      return;
    }
    element.style.minHeight = "";
    lastHeight.current = element.offsetHeight;
  });

  return ref;
}
