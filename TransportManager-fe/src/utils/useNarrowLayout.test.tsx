import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { setScreen } from "../test/screenWidth";
import { useNarrowLayout } from "./useNarrowLayout";

describe("useNarrowLayout", () => {
  afterEach(() => {
    // Ends any printing a failed print test left open, while the hook is still mounted (the
    // shared cleanup unmounts it afterwards), so the next test does not start in print mode.
    act(() => {
      window.dispatchEvent(new Event("afterprint"));
    });
    vi.restoreAllMocks();
  });

  it("asks the screen-only media query with the shared 860 px breakpoint", () => {
    const matchMedia = vi.spyOn(window, "matchMedia");

    renderHook(() => useNarrowLayout());

    expect(matchMedia.mock.calls.map(([query]) => query)).toContain("screen and (max-width: 860px)");
    expect(new Set(matchMedia.mock.calls.map(([query]) => query))).toEqual(new Set(["screen and (max-width: 860px)"]));
  });

  it.each([
    ["narrow", true],
    ["wide", false],
  ] as const)("returns the layout of a %s screen already on the first render", (layout, narrow) => {
    setScreen(layout);
    const values: boolean[] = [];

    renderHook(() => {
      const value = useNarrowLayout();
      values.push(value);
      return value;
    });

    expect(values[0]).toBe(narrow);
    expect(new Set(values)).toEqual(new Set([narrow]));
  });

  it("updates when the width crosses the breakpoint in either direction", () => {
    const { result } = renderHook(() => useNarrowLayout());
    expect(result.current).toBe(false);

    setScreen("narrow");
    expect(result.current).toBe(true);

    setScreen("wide");
    expect(result.current).toBe(false);
  });

  it("stops listening when unmounted", () => {
    const removed = vi.fn();
    const original = window.matchMedia;
    vi.spyOn(window, "matchMedia").mockImplementation((query) => {
      const list = original(query);
      const remove = list.removeEventListener.bind(list);
      list.removeEventListener = ((type: string, listener: EventListener) => {
        removed(type);
        remove(type, listener);
      }) as MediaQueryList["removeEventListener"];
      return list;
    });
    const { unmount } = renderHook(() => useNarrowLayout());

    unmount();

    expect(removed).toHaveBeenCalledWith("change");
  });

  it("reports the wide layout from beforeprint until afterprint, at once, although the screen query still matches", () => {
    setScreen("narrow");
    const { result } = renderHook(() => useNarrowLayout());
    expect(result.current).toBe(true);

    window.dispatchEvent(new Event("beforeprint"));
    expect(result.current).toBe(false);
    expect(window.matchMedia("screen and (max-width: 860px)").matches).toBe(true);

    act(() => {
      window.dispatchEvent(new Event("afterprint"));
    });
    expect(result.current).toBe(true);
  });

  it("stops listening for printing when unmounted", () => {
    const removed = vi.spyOn(window, "removeEventListener");
    const { unmount } = renderHook(() => useNarrowLayout());

    unmount();

    const types = removed.mock.calls.map(([type]) => type);
    expect(types).toContain("beforeprint");
    expect(types).toContain("afterprint");
  });
});
