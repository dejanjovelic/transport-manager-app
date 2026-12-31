import { QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter, useNavigate, type NavigateFunction } from "react-router-dom";
import { App } from "../App";
import { api } from "../api/api";
import { createQueryClient } from "../api/queryClient";
import { AuthProvider } from "../context/AuthContext";
import { renderApp } from "../test/renderApp";
import { setScreenWidth } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import {
  createSessionServer,
  installTestClock,
  reply,
  testUser,
  trackActivityRenewal,
} from "../test/sessionTestServer";
import { focusables } from "../utils/focusables";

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
  server.on("get /vehicles", (config) => reply(config, { status: 200, data: emptyList }));
  server.on("get /users", (config) => reply(config, { status: 200, data: { ...emptyList, activeAccountCount: 1 } }));
  server.on("post /auth/sign-out", (config) => reply(config, { status: 204 }));
  api.defaults.adapter = server.adapter;
  return { server, ...renderApp(route) };
}

const sideMenu = () => screen.getByRole("complementary");
const menuNavigation = () => screen.getByRole("navigation", { name: "Meni" });
const menuButton = () => screen.getByRole("button", { name: "Meni" });
const topBar = () => screen.getByRole("banner");
const brandLink = () => screen.getByRole("link", { name: "TransportManager – Početna stranica" });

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
  ])("shows %s inside the layout, with the menu button and the brand link in the top bar", async (route, heading) => {
    start(route);

    expect(await screen.findByRole("heading", { name: heading, level: 1 })).toBeInTheDocument();
    expect(menuNavigation()).toBeInTheDocument();
    expect(within(topBar()).getByRole("button", { name: "Meni" })).toBe(menuButton());
    const brand = within(topBar()).getByRole("link", { name: "TransportManager – Početna stranica" });
    expect(brand).toHaveAttribute("href", "/");
    expect(brand).toHaveTextContent("TransportManager");
    expect(brand.querySelector(".brand__logo")).toHaveAttribute("aria-hidden", "true");
    expect(sideMenu()).not.toHaveTextContent("TransportManager");
    expect(sideMenu().querySelector(".brand")).toBeNull();
  });

  it.each([
    ["/", "Dobro došli, Petar."],
    ["/lozinka", "Promena lozinke"],
    ["/vozaci", "Vozači"],
    ["/korisnici", "Korisnici"],
  ])("shows nothing above the title of %s: no breadcrumbs and no TransportManager line", async (route, heading) => {
    start(route);

    const title = await screen.findByRole("heading", { name: heading, level: 1 });
    // On /korisnici the title shares its head with Novi korisnik.
    const titleBlock = title.closest(".page-head") ?? title;
    expect(titleBlock.previousElementSibling).toBeNull();
    const page = title.closest("main")!;
    expect(page).not.toHaveTextContent("TransportManager");
    expect(page.querySelector(".eyebrow")).toBeNull();
  });

  it("opens the home page from the brand link", async () => {
    const user = userEvent.setup();
    start("/vozaci");
    await screen.findByRole("heading", { name: "Vozači", level: 1 });

    await user.click(brandLink());

    expect(await screen.findByRole("heading", { name: "Dobro došli, Petar.", level: 1 })).toBeInTheDocument();
  });

  it("moves Tab from the menu button to the brand link, the first item after it in the top bar", async () => {
    const user = userEvent.setup();
    start("/");
    await screen.findByText("Dobro došli, Petar.");
    menuButton().focus();

    await user.tab();

    expect(brandLink()).toHaveFocus();
    // On a wide screen the styles hide the menu button (checked in sideMenuStyles.test.ts), so
    // the brand link is then the first focusable item in the top bar.
    expect(focusables(topBar())).toEqual([menuButton(), brandLink()]);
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

  it("shows Početna, Vozači, Vozila, Klijenti, Gradovi, and Korisnici under their headings to an administrator", async () => {
    start("/");
    await screen.findByText("Dobro došli, Petar.");

    const nav = menuNavigation();
    expect(within(nav).getAllByRole("link").map((link) => link.textContent)).toEqual(["Početna", "Vozači", "Vozila", "Klijenti", "Gradovi", "Korisnici"]);
    expect(within(within(nav).getByRole("list", { name: "Glavni meni" })).getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Početna",
      "Vozači",
      "Vozila",
    ]);
    expect(within(within(nav).getByRole("list", { name: "Šifarnici" })).getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Klijenti",
      "Gradovi",
    ]);
    expect(within(within(nav).getByRole("list", { name: "Administracija" })).getByRole("link")).toHaveTextContent("Korisnici");
  });

  it.each(["Operator", "Viewer"])("shows only Početna, Vozači, Vozila, Klijenti, and Gradovi and no Administracija heading to a %s", async (role) => {
    start("/", { role });
    await screen.findByText("Dobro došli, Petar.");

    const nav = menuNavigation();
    expect(within(nav).getAllByRole("link").map((link) => link.textContent)).toEqual(["Početna", "Vozači", "Vozila", "Klijenti", "Gradovi"]);
    expect(within(within(nav).getByRole("list", { name: "Šifarnici" })).getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Klijenti",
      "Gradovi",
    ]);
    expect(within(nav).queryByText("Administracija")).not.toBeInTheDocument();
  });

  it("highlights only the entry of the current page", async () => {
    start("/vozaci");
    await screen.findByRole("heading", { name: "Vozači", level: 1 });

    const nav = menuNavigation();
    expect(within(nav).getByRole("link", { name: "Vozači" })).toHaveAttribute("aria-current", "page");
    expect(within(nav).getByRole("link", { name: "Početna" })).not.toHaveAttribute("aria-current");
    expect(within(nav).getByRole("link", { name: "Vozila" })).not.toHaveAttribute("aria-current");
    expect(within(nav).getByRole("link", { name: "Korisnici" })).not.toHaveAttribute("aria-current");
  });

  it("navigates to every page from its entry", async () => {
    const user = userEvent.setup();
    start("/");
    await screen.findByText("Dobro došli, Petar.");

    await user.click(within(menuNavigation()).getByRole("link", { name: "Vozači" }));
    expect(await screen.findByRole("heading", { name: "Vozači", level: 1 })).toBeInTheDocument();

    await user.click(within(menuNavigation()).getByRole("link", { name: "Vozila" }));
    expect(await screen.findByRole("heading", { name: "Vozila", level: 1 })).toBeInTheDocument();
    expect(within(menuNavigation()).getByRole("link", { name: "Vozila" })).toHaveAttribute("aria-current", "page");

    await user.click(within(menuNavigation()).getByRole("link", { name: "Korisnici" }));
    expect(await screen.findByRole("heading", { name: "Korisnici", level: 1 })).toBeInTheDocument();
    expect(within(menuNavigation()).getByRole("link", { name: "Korisnici" })).toHaveAttribute("aria-current", "page");

    await user.click(within(sideMenu()).getByRole("link", { name: "Promeni lozinku" }));
    expect(await screen.findByRole("heading", { name: "Promena lozinke", level: 1 })).toBeInTheDocument();

    await user.click(within(menuNavigation()).getByRole("link", { name: "Početna" }));
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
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

    it("opens from the menu button, moves focus into the menu, and makes only the page inert", async () => {
      await openMenu();

      expect(menuButton()).toHaveAttribute("aria-expanded", "true");
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(within(menuNavigation()).getByRole("link", { name: "Početna" })).toHaveFocus();
      expect(document.querySelector(".app-layout__main")).toHaveAttribute("inert");
      expect(screen.getByText("Dobro došli, Petar.").closest("[inert]")).not.toBeNull();
      expect(topBar().closest("[inert]")).toBeNull();
      expect(sideMenu().closest("[inert]")).toBeNull();
    });

    it("closes on a second tap on the menu button, with focus on the menu button", async () => {
      const user = await openMenu();

      await user.click(menuButton());

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      expect(menuButton()).toHaveAttribute("aria-expanded", "false");
      await waitFor(() => expect(menuButton()).toHaveFocus());
      expect(document.querySelector(".app-layout__main")).not.toHaveAttribute("inert");
    });

    it.each([
      ["/vozaci", "Vozači"],
      ["/", "Dobro došli, Petar."],
    ])(
      "closes when the brand link is followed from %s, opens the home page, and returns focus to the menu button",
      async (route, heading) => {
        const user = userEvent.setup();
        start(route);
        await screen.findByRole("heading", { name: heading, level: 1 });
        await user.click(menuButton());

        await user.click(brandLink());

        expect(await screen.findByRole("heading", { name: "Dobro došli, Petar.", level: 1 })).toBeInTheDocument();
        expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
        expect(menuButton()).toHaveAttribute("aria-expanded", "false");
        await waitFor(() => expect(menuButton()).toHaveFocus());
      },
    );

    it("closes on Escape while focus is in the top bar and returns focus to the menu button", async () => {
      const user = await openMenu();
      brandLink().focus();

      await user.keyboard("{Escape}");

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      await waitFor(() => expect(menuButton()).toHaveFocus());
    });

    it("cycles Tab and Shift+Tab only through the top bar, the menu entries, and the user box", async () => {
      const user = userEvent.setup();
      start("/korisnici");
      await screen.findByRole("heading", { name: "Korisnici", level: 1 });
      await user.click(menuButton());
      const menu = within(sideMenu());
      const cycle = [
        menuButton(),
        brandLink(),
        menu.getByRole("link", { name: "Početna" }),
        menu.getByRole("link", { name: "Vozači" }),
        menu.getByRole("link", { name: "Vozila" }),
        menu.getByRole("link", { name: "Klijenti" }),
        menu.getByRole("link", { name: "Gradovi" }),
        menu.getByRole("link", { name: "Korisnici" }),
        menu.getByRole("link", { name: "Promeni lozinku" }),
        menu.getByRole("button", { name: "Odjavi se" }),
      ];
      // The page below has controls of its own that Tab must never reach.
      const page = document.querySelector("main") as HTMLElement;
      expect(page.querySelectorAll("button").length).toBeGreaterThan(0);
      expect(cycle[2]).toHaveFocus();

      const forward: HTMLElement[] = [];
      for (let step = 0; step < cycle.length; step += 1) {
        await user.tab();
        forward.push(document.activeElement as HTMLElement);
      }
      expect(forward).toEqual([...cycle.slice(3), ...cycle.slice(0, 3)]);

      const backward: HTMLElement[] = [];
      for (let step = 0; step < cycle.length; step += 1) {
        await user.tab({ shift: true });
        backward.push(document.activeElement as HTMLElement);
      }
      expect(backward).toEqual([cycle[1], cycle[0], ...cycle.slice(2).reverse()]);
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

  // The menu is hidden behind the menu button at 1520 px or less, not only on a narrow screen
  // (860 px or less). The tests above run at the shared setup's 1280 px, inside that range.
  describe("menu when the window width changes", () => {
    async function openMenuAt(width: number) {
      setScreenWidth(width);
      const user = userEvent.setup();
      start("/");
      await screen.findByText("Dobro došli, Petar.");
      await user.click(menuButton());
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      return user;
    }

    const expectMenuOpen = () => {
      expect(menuButton()).toHaveAttribute("aria-expanded", "true");
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(document.querySelector(".app-layout__main")).toHaveAttribute("inert");
    };

    it("stays open when a narrow window becomes wider than 860 px but not wider than 1520 px", async () => {
      await openMenuAt(390);

      setScreenWidth(861);
      expectMenuOpen();
      setScreenWidth(1520);
      expectMenuOpen();
    });

    it("stays open when a medium-wide window becomes narrow and medium-wide again", async () => {
      await openMenuAt(1280);

      setScreenWidth(860);
      expectMenuOpen();
      setScreenWidth(861);
      expectMenuOpen();
    });

    it("closes when the window becomes wider than 1520 px, without moving focus to the menu button", async () => {
      await openMenuAt(1520);
      const focusedEntry = within(menuNavigation()).getByRole("link", { name: "Početna" });
      expect(focusedEntry).toHaveFocus();

      setScreenWidth(1521);

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      expect(menuButton()).toHaveAttribute("aria-expanded", "false");
      expect(document.querySelector(".app-layout__main")).not.toHaveAttribute("inert");
      expect(focusedEntry).toHaveFocus();
      expect(menuButton()).not.toHaveFocus();
    });

    it("closes when a narrow window becomes wider than 1520 px", async () => {
      await openMenuAt(390);

      setScreenWidth(1600);

      expect(screen.queryByTestId("side-menu-backdrop")).not.toBeInTheDocument();
      expect(document.querySelector(".app-layout__main")).not.toHaveAttribute("inert");
    });
  });

  describe("menu on a narrow screen with the session warning", () => {
    let clock: ReturnType<typeof installTestClock>;

    afterEach(() => {
      // Unmount first, so no render runs on the real clock with fake-clock deadlines.
      cleanup();
      clock.uninstall();
    });

    async function openMenuWithIdleWarning() {
      clock = installTestClock();
      const server = createSessionServer({ idleSeconds: 180, absoluteSeconds: 480, warningLeadSeconds: 60 });
      api.defaults.adapter = server.adapter;
      const renewedBy = trackActivityRenewal();
      renderApp("/");
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
      await screen.findByText("Dobro došli, Petar.");
      await renewedBy(server, () => user.click(menuButton()));
      await clock.advance(125_000);
      const warning = await screen.findByRole("alertdialog", { name: "Sesija uskoro ističe zbog neaktivnosti" });
      return { user, continueButton: within(warning).getByRole("button", { name: "Nastavi sesiju" }) };
    }

    it("adds the warning's controls to the Tab cycle without moving focus to the warning", async () => {
      const { user, continueButton } = await openMenuWithIdleWarning();
      const signOut = within(sideMenu()).getByRole("button", { name: "Odjavi se" });

      expect(within(menuNavigation()).getByRole("link", { name: "Početna" })).toHaveFocus();

      signOut.focus();
      await user.tab();
      expect(continueButton).toHaveFocus();
      await user.tab();
      expect(menuButton()).toHaveFocus();
      await user.tab();
      expect(brandLink()).toHaveFocus();

      await user.tab({ shift: true });
      expect(menuButton()).toHaveFocus();
      await user.tab({ shift: true });
      expect(continueButton).toHaveFocus();
      await user.tab({ shift: true });
      expect(signOut).toHaveFocus();
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
    });

    it("stays open, with the warning, when Escape is pressed in the session warning", async () => {
      const { user, continueButton } = await openMenuWithIdleWarning();
      continueButton.focus();

      await user.keyboard("{Escape}");

      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: "Sesija uskoro ističe zbog neaktivnosti" })).toBeInTheDocument();
      expect(continueButton).toHaveFocus();
    });

    it("leaves Tab and Escape to the session check screen while the layout is inert", async () => {
      clock = installTestClock();
      const server = createSessionServer({ idleSeconds: 180, absoluteSeconds: 480, warningLeadSeconds: 60 });
      api.defaults.adapter = server.adapter;
      const renewedBy = trackActivityRenewal();
      renderApp("/");
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
      await screen.findByText("Dobro došli, Petar.");
      await renewedBy(server, () => user.click(menuButton()));
      server.state.offline = true;

      await clock.advance(185_000);

      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      const retry = await within(check).findByRole("button", { name: "Pokušaj ponovo" });
      const menu = document.getElementById("side-menu");
      expect(menu?.closest("[inert]")).not.toBeNull();
      retry.focus();

      expect(fireEvent.keyDown(retry, { key: "Tab" })).toBe(true);
      expect(menu?.contains(document.activeElement)).toBe(false);
      expect(fireEvent.keyDown(retry, { key: "Tab", shiftKey: true })).toBe(true);
      expect(menu?.contains(document.activeElement)).toBe(false);

      fireEvent.keyDown(retry, { key: "Escape" });
      expect(screen.getByTestId("side-menu-backdrop")).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: "Provera sesije" })).toBeInTheDocument();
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
