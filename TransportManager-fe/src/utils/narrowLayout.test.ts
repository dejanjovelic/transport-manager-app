/// <reference types="vite/client" />
import { describe, expect, it } from "vitest";
import breakpointsScss from "../styles/_breakpoints.scss?raw";
import { narrowLayoutMaxWidthPx } from "./narrowLayout";

describe("narrow layout breakpoint", () => {
  it("has the same value in the shared SCSS variable and the TypeScript constant", () => {
    const match = /^\$narrow-layout-max:\s*(\d+)px\s*;/m.exec(breakpointsScss);

    expect(match, "$narrow-layout-max is not defined in px").not.toBeNull();
    expect(Number(match![1])).toBe(narrowLayoutMaxWidthPx);
  });
});
