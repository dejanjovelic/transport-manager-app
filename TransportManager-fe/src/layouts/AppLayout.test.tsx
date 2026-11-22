import { QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter, useNavigate, type NavigateFunction } from "react-router-dom";
import { App } from "../App";
import { api } from "../api/api";
import { createQueryClient } from "../api/queryClient";
import { AuthProvider } from "../context/AuthContext";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, installTestClock, reply, testUser } from "../test/sessionTestServer";

const emptyList = { items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 0 };

function start(route: string, options: { role?: string; requiresPasswordChange?: boolean; anonymous?: boolean } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    options.anonymous
      ? reply(config, { status: 401 })
      : reply(config, {
          status: 200,
          data: {
            ...testUser,
            role: options.role ?? "Administrator",
            requiresPasswordChange: options.requiresPasswordChange ?? false,
            ...defaultLifetime,
          },
        }),
  );
  server.on("get /drivers", (config) => reply(config, { status: 200, data: emptyList }));
  server.on("get /users", (config) => reply(config, { status: 200, data: { ...emptyList, activeAccountCount: 1 } }));
  server.on("post /auth/sign-out", (config) => reply(config, { status: 204 }));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

const sideMenu = () => screen.getByRole("complementary");
const menuNavigation = () => screen.getByRole("navigation", { name: "Meni" });
const menuButton = () => screen.getByRole("button", { name: "Meni" });
const trail = () => document.querySelector(".top-bar__trail") as HTMLElement;

describe("shared layout with the side menu", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each([
    ["/", "Dobro došli, Petar."],
    ["/lozinka", "Promena lozinke"],
    ["/vozaci", "Vozači"],
    ["/korisnici", "Korisnici"],
  ])("shows %s inside the layout", async (route, heading) => {
    start(route);

    expect(await screen.findByRole("heading", { name: heading, level: 1 })).toBeInTheDocument();
    expect(menuNavigation()).toBeInTheDocument();
    expect(menuButton()).toBeInTheDocument();
    expect(within(sideMenu()).getByText("Manager")).toBeInTheDocument();
  });

  it("does not show the menu on the sign-in page", async () => {
    start("/", { anonymous: true });

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "Meni" })).not.toBeInTheDocument();
    expect(screen.queryByRole("complementary")).not.toBeInTheDocument();
  });

  it("does not show the menu on the mandatory password change", async () => {
    start("/", { requiresPasswordChange: true });

    expect(await screen.findByRole("heading", { name: "Promena lozinke je obavezna" })).toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "Meni" })).not.toBeInTheDocument();
    expect(screen.queryByRole("complementary")).not.toBeInTheDocument();
  });

  it("shows Početna, Vozači, and Korisnici under their headings to an administrator", async () => {
    start("/");
    await screen.findByText("Dobro došli, Petar.");

    const nav = menuNavigation();
    expect(within(nav).getAllByRole("link").map((link) => link.textContent)).toEqual(["Početna", "Vozači", "Korisnici"]);
    expect(within(nav).getByRole("list", { name: "Glavni meni" })).toBeInTheDocument();
    expect(within(within(nav).getByRole("list", { name: "Administracija" })).getByRole("link")).toHaveTextContent("Korisnici");
  });

  it.each(["Operator", "Viewer"])("shows only Početna and Vozači and no Administracija heading to a %s", async (role) => {
    start("/", { role });
    await screen.findByText("Dobro došli, Petar.");

    const nav = menuNavigation();
    expect(within(nav).getAllByRole("link").map((link) => link.textContent)).toEqual(["Početna", "Vozači"]);
    expect(within(nav).queryByText("Administracija")).not.toBeInTheDocument();
  });

  it("highlights only the entry of the current page", async () => {
    start("/vozaci");
    await screen.findByRole("heading", { name: "Vozači", level: 1 });

    const nav = menuNavigation();
    expect(within(nav).getByRole("link", { name: "Vozači" })).toHaveAttribute("aria-current", "page");
    expect(within(nav).getByRole("link", { name: "Početna" })).not.toHaveAttribute("aria-current");
    expect(within(nav).getByRole("link", { name: "Korisnici" })).not.toHaveAttribute("aria-current");
    expect(within(trail()).getByText("Glavni meni")).toBeInTheDocument();
    expect(within(trail()).getByText("Vozači").tagName).toBe("STRONG");
  });

  it("navigates to every page from its entry and updates the trail", async () => {
    const user = userEvent.setup();
    start("/");
    await screen.findByText("Dobro došli, Petar.");

    await user.click(within(menuNavigation()).getByRole("link", { name: "Vozači" }));
    expect(await screen.findByRole("heading", { name: "Vozači", level: 1 })).toBeInTheDocument();

    await user.click(within(menuNavigation()).getByRole("link", { name: "Korisnici" }));
    expect(await screen.findByRole("heading", { name: "Korisnici", level: 1 })).toBeInTheDocument();
    expect(trail()).toHaveTextContent("AdministracijaKorisnici");
    expect(within(menuNavigation()).getByRole("link", { name: "Korisnici" })).toHaveAttribute("aria-current", "page");

    await user.click(within(sideMenu()).getByRole("link", { name: "Promeni lozinku" }));
    expect(await screen.findByRole("heading", { name: "Promena lozinke", level: 1 })).toBeInTheDocument();
    expect(trail()).toHaveTextContent(/^Promeni lozinku$/);

    await user.click(within(menuNavigation()).getByRole("link", { name: "Početna" }));
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(trail()).toHaveTextContent("Glavni meniPočetna");
  });

  it.each([
    ["Administrator", "Administrator"],
    ["Operator", "Operater"],
    ["Viewer", "Posmatrač"],
  ])("shows the full name and the role label of a %s in the user box", async (role, label) => {
    start("/", { role });
    await screen.findByText("Dobro došli, Petar.");

    const menu = within(sideMenu());
    expect(menu.getByText("Petar Petrović")).toBeInTheDocument();
    expect(menu.getByText(label)).toHaveClass("user-box__role");
    expect(menu.getByText("PP")).toHaveAttribute("aria-hidden", "true");
    expect(menu.getByRole("link", { name: "Promeni lozinku" })).toHaveAttribute("href", "/lozinka");
  });

  it("signs out from the menu", async () => {
    const user = userEvent.setup();
    const { server } = start("/");
    await screen.findByText("Dobro došli, Petar.");

    await user.click(within(sideMenu()).getByRole("button", { name: "Odjavi se" }));

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(server.calls("post", "/auth/sign-out")).toBe(1);
  });

  describe("menu on a narrow screen", () => {
    async function openMenu() {
      const user = userEvent.setup();
      start("/");
      await screen.findByText("Dobro došli, Petar.");
      await user.click(menuButton());
      return user;
    }

    it("opens from the menu button, moves focus into the menu, and makes the page inert", async () => {
      await openMenu();

      expect(menuButton()).toHaveAttribute("aria-expanded", "true");
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(within(menuNavigation()).getByRole("link", { name: "Početna" })).toHaveFocus();
      expect(document.querySelector(".app-layout__main")).toHaveAttribute("inert");
    });

    it("closes on a tap on the backdrop and returns focus to the menu button", async () => {
      const user = await openMenu();

      await user.click(screen.getByTestId("side-menu-backdrop"));

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      await waitFor(() => expect(menuButton()).toHaveFocus());
      expect(menuButton()).toHaveAttribute("aria-expanded", "false");
      expect(document.querySelector(".app-layout__main")).not.toHaveAttribute("inert");
    });

    it("closes on Escape and returns focus to the menu button", async () => {
      const user = await openMenu();

      await user.keyboard("{Escape}");

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      await waitFor(() => expect(menuButton()).toHaveFocus());
    });

    it("closes when an entry is chosen, opens its page, and returns focus to the menu button", async () => {
      const user = await openMenu();

      await user.click(within(menuNavigation()).getByRole("link", { name: "Vozači" }));

      expect(await screen.findByRole("heading", { name: "Vozači", level: 1 })).toBeInTheDocument();
      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      await waitFor(() => expect(menuButton()).toHaveFocus());
    });

    it("closes on Escape after a click on plain text in the menu has left nothing focused", async () => {
      const user = await openMenu();

      await user.click(within(sideMenu()).getByText("Petar Petrović"));
      expect(document.activeElement).toBe(document.body);
      await user.keyboard("{Escape}");

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      await waitFor(() => expect(menuButton()).toHaveFocus());
    });

    it.each([
      ["Back", -1, "/vozaci", "Dobro došli, Petar."],
      ["Forward", 1, "/", "Vozači"],
    ] as const)(
      "closes on browser %s navigation, shows the page, and returns focus to the menu button",
      async (_direction, delta, firstRoute, shownText) => {
        const user = userEvent.setup();
        const history = startWithHistory(["/", "/vozaci"], firstRoute === "/vozaci" ? 1 : 0);
        await screen.findByRole("heading", { name: firstRoute === "/" ? "Dobro došli, Petar." : "Vozači", level: 1 });
        await user.click(menuButton());
        expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();

        await act(async () => {
          await history.navigate(delta);
        });

        expect(await screen.findByRole("heading", { name: shownText, level: 1 })).toBeInTheDocument();
        expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
        await waitFor(() => expect(menuButton()).toHaveFocus());
      },
    );
  });

  describe("menu on a narrow screen with the session warning", () => {
    let clock: ReturnType<typeof installTestClock>;

    afterEach(() => {
      clock.uninstall();
    });

    it("stays open, with the warning, when Escape is pressed in the session warning", async () => {
      clock = installTestClock();
      const server = createSessionServer({ idleSeconds: 180, absoluteSeconds: 480, warningLeadSeconds: 60 });
      api.defaults.adapter = server.adapter;
      renderApp("/");
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
      await screen.findByText("Dobro došli, Petar.");
      await user.click(menuButton());
      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: "Sesija uskoro ističe zbog neaktivnosti" });
      const continueButton = within(warning).getByRole("button", { name: "Nastavi sesiju" });
      continueButton.focus();

      await user.keyboard("{Escape}");

      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: "Sesija uskoro ističe zbog neaktivnosti" })).toBeInTheDocument();
      expect(continueButton).toHaveFocus();
    });
  });
});

/** Like `renderApp`, with the router's own Back and Forward, which jsdom's history does not drive. */
function startWithHistory(entries: string[], index: number) {
  const server = createSessionServer();
  server.on("get /drivers", (config) => reply(config, { status: 200, data: emptyList }));
  api.defaults.adapter = server.adapter;
  const history: { navigate: NavigateFunction } = { navigate: () => undefined };
  function HistoryControl() {
    history.navigate = useNavigate();
    return null;
  }
  render(
    <QueryClientProvider client={createQueryClient()}>
      <MemoryRouter initialEntries={entries} initialIndex={index}>
        <HistoryControl />
        <AuthProvider>
          <App />
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return history;
}
