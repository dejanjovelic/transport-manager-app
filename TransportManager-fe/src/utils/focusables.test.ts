import { describe, expect, it } from "vitest";
import { takesFocusOnPress } from "./focusables";

function element(html: string): Element {
  const host = document.createElement("div");
  host.innerHTML = html;
  return host.querySelector("[data-target]")!;
}

describe("takesFocusOnPress", () => {
  it("does not count a container that only code can focus, such as the side panel", () => {
    expect(takesFocusOnPress(element('<section tabindex="-1"><h2 data-target>Naslov</h2></section>'))).toBe(false);
  });

  it("counts an element that Tab can reach", () => {
    expect(takesFocusOnPress(element('<div tabindex="0"><span data-target>Tekst</span></div>'))).toBe(true);
  });

  it("counts a native control even when Tab skips it, such as a menu item", () => {
    expect(takesFocusOnPress(element('<section tabindex="-1"><button tabindex="-1"><span data-target>Stavka</span></button></section>'))).toBe(true);
  });

  it("counts a label, which passes the press on to its field", () => {
    expect(takesFocusOnPress(element('<section tabindex="-1"><label data-target>Polje</label></section>'))).toBe(true);
  });
});
