import { QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useEffect } from "react";
import { MemoryRouter, useLocation, useNavigate, type NavigateFunction } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../App";
import { api } from "../api/api";
import { createQueryClient } from "../api/queryClient";
import type { CreateUserResponse, UserList } from "../api/users";
import { expectDialogIcon } from "../test/dialogIcon";
import { createSessionServer, reply } from "../test/sessionTestServer";
import { AuthProvider } from "./AuthContext";
import { findActiveAccountCount } from "../test/activeAccounts";

const temporaryPassword = "Ab3#kmnpQrst";

const list: UserList = {
  items: [],
  page: 1,
  pageSize: 25,
  totalCount: 0,
  totalPages: 0,
  activeAccountCount: 1,
};

const created: CreateUserResponse = {
  user: {
    id: "id-novi",
    username: "novi.korisnik",
    firstName: "Marko",
    lastName: "Marković",
    role: "Viewer",
    isActive: true,
    email: null,
    phoneNumber: null,
    isLockedOut: false,
    mustChangePassword: true,
    concurrencyStamp: "stamp-1",
  },
  temporaryPassword,
};

const probe: { navigate: NavigateFunction | null; location: string } = { navigate: null, location: "" };

/** Outside the routes, like the browser's own Back button. */
function RouterProbe() {
  const navigate = useNavigate();
  const current = useLocation();
  useEffect(() => {
    probe.navigate = navigate;
    probe.location = `${current.pathname}${current.search}${current.hash}`;
  }, [navigate, current]);
  return null;
}

async function showPassword() {
  const server = createSessionServer();
  server.on("get /users", (config) => reply(config, { status: 200, data: list }));
  server.on("post /users", (config) => reply(config, { status: 201, data: created }));
  api.defaults.adapter = server.adapter;
  const queryClient = createQueryClient();
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={["/", "/korisnici"]} initialIndex={1}>
        <AuthProvider>
          <RouterProbe />
          <App />
        </AuthProvider>
      </MemoryRouter>
    </QueryClientProvider>,
  );
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await findActiveAccountCount(1, { timeout: 10_000 });
  await userEvent.click(screen.getByRole("button", { name: "Novi korisnik" }));
  const form = screen.getByRole("dialog", { name: "Novi korisnik" });
  await userEvent.type(within(form).getByLabelText("Korisničko ime"), "novi.korisnik", { delay: null });
  await userEvent.type(within(form).getByLabelText("Ime"), "Marko", { delay: null });
  await userEvent.type(within(form).getByLabelText("Prezime"), "Marković", { delay: null });
  await userEvent.selectOptions(within(form).getByLabelText("Uloga"), "Viewer");
  await userEvent.click(within(form).getByRole("button", { name: "Sačuvaj" }));
  const dialog = await screen.findByRole("dialog", { name: "Privremena lozinka" });
  return { server, queryClient, dialog };
}

/** Whether a listener asked the browser to warn, through the standard preventDefault(). */
function fireBeforeUnload() {
  const event = new Event("beforeunload", { cancelable: true });
  const preventDefault = vi.spyOn(event, "preventDefault");
  window.dispatchEvent(event);
  return preventDefault.mock.calls.length > 0;
}

const closeButton = { name: "Lozinka je kopirana, zatvori" };

// Each test drives the whole app through a form; on a slow machine that takes several seconds.
describe("one-time password dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;
  const setItem = vi.spyOn(Storage.prototype, "setItem");

  beforeEach(() => {
    setItem.mockClear();
    sessionStorage.clear();
    localStorage.clear();
  });

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("shows the key-round icon circle above the title, hidden from screen readers", async () => {
    const { dialog } = await showPassword();

    expectDialogIcon(dialog, "key-round", "success");
  });

  it("shows the username and the password and closes only through its explicit button", async () => {
    const { dialog } = await showPassword();

    expect(within(dialog).getByText("novi.korisnik")).toBeInTheDocument();
    expect(within(dialog).getByText(temporaryPassword)).toBeInTheDocument();

    await userEvent.keyboard("{Escape}");
    await userEvent.click(document.querySelector(".dialog-backdrop")!);
    expect(screen.getByRole("dialog", { name: "Privremena lozinka" })).toBeInTheDocument();

    await userEvent.click(within(dialog).getByRole("button", closeButton));
    expect(screen.queryByRole("dialog", { name: "Privremena lozinka" })).not.toBeInTheDocument();
    expect(screen.queryByText(temporaryPassword)).not.toBeInTheDocument();
  });

  it("makes the page underneath inert while it is open", async () => {
    const { dialog } = await showPassword();

    // The page lives in the dialog layer's underlay; the session UI is outside it.
    const content = document.querySelector(".dialog-underlay");
    expect(content).not.toBeNull();
    expect(content).toHaveAttribute("inert");
    expect(content).not.toContainElement(dialog);

    await userEvent.click(within(dialog).getByRole("button", closeButton));
    expect(content).not.toHaveAttribute("inert");
  });

  it("survives in-app navigation, including Back, while the page underneath changes", async () => {
    await showPassword();

    await act(async () => {
      await probe.navigate!(-1);
    });
    await waitFor(() => expect(probe.location).toBe("/"));
    expect(screen.getByRole("dialog", { name: "Privremena lozinka" })).toBeInTheDocument();

    await act(async () => {
      await probe.navigate!("/lozinka");
    });
    await waitFor(() => expect(probe.location).toBe("/lozinka"));
    expect(screen.getByText(temporaryPassword)).toBeInTheDocument();
  });

  it("warns on reload or tab close only while it is open", async () => {
    const { dialog } = await showPassword();

    expect(fireBeforeUnload()).toBe(true);

    await userEvent.click(within(dialog).getByRole("button", closeButton));
    expect(fireBeforeUnload()).toBe(false);
  });

  it("keeps the password out of web storage, the URL, and the query cache", async () => {
    const { queryClient } = await showPassword();

    const stored = setItem.mock.calls.map((call) => call.join("="));
    expect(stored.join("\n")).not.toContain(temporaryPassword);
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(temporaryPassword);
    expect(JSON.stringify({ ...localStorage })).not.toContain(temporaryPassword);
    expect(probe.location).not.toContain(temporaryPassword);
    expect(window.location.href).not.toContain(temporaryPassword);
    const cached = queryClient.getQueryCache().getAll().map((query) => query.state.data);
    expect(JSON.stringify(cached)).not.toContain(temporaryPassword);
  });

  it("copies the password with the copy button", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    const { dialog } = await showPassword();
    // userEvent installs its own clipboard on setup; this replaces it for the click.
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });

    await userEvent.click(within(dialog).getByRole("button", { name: "Kopiraj" }));

    expect(writeText).toHaveBeenCalledWith(temporaryPassword);
    expect(within(dialog).getByRole("button", { name: "Kopirano" })).toBeInTheDocument();
  });

  it("asks to copy by hand when copying fails", async () => {
    const { dialog } = await showPassword();
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText: vi.fn().mockRejectedValue(new Error("denied")) },
      configurable: true,
    });

    await userEvent.click(within(dialog).getByRole("button", { name: "Kopiraj" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(
      "Kopiranje nije uspelo. Prepišite lozinku ručno.",
    );
  });

  it("is cleared with the other private data on a confirmed session loss", async () => {
    const { server, queryClient } = await showPassword();
    server.state.revoked = true;
    server.on("get /users", (config) => reply(config, { status: 401 }));

    // Any request of the session that gets a 401 confirms the loss.
    await act(() => queryClient.refetchQueries({ queryKey: ["users", "list"] }));

    await waitFor(() => expect(probe.location).toBe("/login"));
    expect(screen.queryByRole("dialog", { name: "Privremena lozinka" })).not.toBeInTheDocument();
    expect(screen.queryByText(temporaryPassword)).not.toBeInTheDocument();
    expect(fireBeforeUnload()).toBe(false);
  });
});
