import "@testing-library/jest-dom/vitest";
import { cleanup, configure } from "@testing-library/react";
import { afterEach } from "vitest";

// How long findBy… and waitFor keep looking (default 1 s). Every page of a normal session now
// renders inside the side-menu layout, and a file's first render can take over 1 s while the
// whole suite runs in parallel. A passing test is not slowed down; only a failure reports later.
configure({ asyncUtilTimeout: 3000 });

afterEach(() => cleanup());
