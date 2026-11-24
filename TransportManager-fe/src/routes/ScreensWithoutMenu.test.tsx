import { screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CurrentSession } from "../api/authentication";
import { getCurrentSession } from "../api/authentication";
import { renderApp } from "../test/renderApp";
import { defaultLifetime, withDeadlines } from "../test/sessionFixtures";

vi.mock("../api/authentication", async (importOriginal) => {
  const actual = await importOriginal<typeof import("../api/authentication")>();
  return { ...actual, getCurrentSession: vi.fn() };
});

const restrictedSession: CurrentSession = {
  username: "petar",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Operator",
  requiresPasswordChange: true,
  ...defaultLifetime,
};

/** The brand on top of the centred card: the decorative truck square and the name. */
function expectBrandAndNoSideMenu() {
  const brand = document.querySelector(".auth-card > .brand:first-child");
  expect(brand).not.toBeNull();
  expect(brand).toHaveTextContent("TransportManager");
  // Plain text, not the top bar's home link.
  expect(brand!.tagName).toBe("DIV");
  expect(brand!.closest("a")).toBeNull();
  expect(brand!.querySelector("a")).toBeNull();
  expect(screen.queryByRole("link", { name: /TransportManager/, hidden: true })).not.toBeInTheDocument();
  expect(brand!.querySelector(".brand__logo")).toHaveAttribute("aria-hidden", "true");
  expect(brand!.querySelector(".brand__logo svg.lucide-truck")).not.toBeNull();
  expect(screen.queryByRole("navigation", { name: "Meni", hidden: true })).not.toBeInTheDocument();
  expect(document.querySelector(".app-layout")).toBeNull();
}

describe("screens without the side menu", () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it("shows sign-in in the centred card with the brand", async () => {
    vi.mocked(getCurrentSession).mockRejectedValue({ isAxiosError: true, response: { status: 401 } });

    renderApp("/login");

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expectBrandAndNoSideMenu();
  });

  it("shows the mandatory password change in the centred card with the brand", async () => {
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines(restrictedSession));

    renderApp("/promena-lozinke");

    expect(await screen.findByRole("heading", { name: "Promena lozinke je obavezna" })).toBeInTheDocument();
    expect(screen.getByText("Petar Petrović")).toBeInTheDocument();
    expectBrandAndNoSideMenu();
  });

  it("shows the start-up session check in the card, still without a role", async () => {
    vi.mocked(getCurrentSession).mockReturnValue(new Promise(() => {}));

    renderApp("/");

    const status = await screen.findByText("Provera sesije...");
    expectBrandAndNoSideMenu();
    expect(status).not.toHaveAttribute("role");
    expect(status).not.toHaveAttribute("aria-live");
    expect(status).not.toHaveAttribute("aria-busy");
  });

  it("shows the start-up connection failure in the card as an alert with its retry", async () => {
    vi.mocked(getCurrentSession).mockRejectedValue({ isAxiosError: true });

    renderApp("/");

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.");
    expect(alert).not.toHaveAttribute("aria-live");
    expect(alert).not.toHaveAttribute("aria-busy");
    expect(alert.querySelector(".notice-strip__icon")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByRole("button", { name: "Pokušaj ponovo" })).toBeInTheDocument();
    expectBrandAndNoSideMenu();
  });
});
