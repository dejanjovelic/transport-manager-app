/// <reference types="vite/client" />
import { describe, expect, it } from "vitest";
import breakpointsScss from "../styles/_breakpoints.scss?raw";
import { sideMenuHiddenMaxWidthPx } from "./sideMenuLayout";

describe("side menu breakpoint", () => {
  it("has the same value in the shared SCSS variable and the TypeScript constant", () => {
    const match = /^\$side-menu-hidden-max:\s*(\d+)px\s*;/m.exec(breakpointsScss);

    expect(match, "$side-menu-hidden-max is not defined in px").not.toBeNull();
    expect(Number(match![1])).toBe(sideMenuHiddenMaxWidthPx);
  });
});
