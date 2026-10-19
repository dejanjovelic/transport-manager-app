import { act, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse } from "axios";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api, requestTimeoutMs } from "../api/api";
import { createQueryClient } from "../api/queryClient";
import { loginNotices } from "../routes/loginNotices";
import { renderApp } from "../test/renderApp";
import {
  createSessionServer,
  installTestClock,
  reply,
  testUser,
  type SessionServerOptions,
} from "../test/sessionTestServer";
import { passwordChangeUncertainMessage } from "../utils/passwordChangeOutcome";

const connectionMessage = "Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.";
const privateKey = ["private-records"];

describe("confirmed loss and connectivity", () => {
  const originalAdapter = api.defaults.adapter;
  let clock: ReturnType<typeof installTestClock>;
  let server: ReturnType<typeof createSessionServer>;

  beforeEach(() => {
    clock = installTestClock();
  });

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    clock.uninstall();
    vi.restoreAllMocks();
  });

  async function start(route = "/", options: SessionServerOptions = {}) {
    server = createSessionServer(options);
    api.defaults.adapter = server.adapter;
    const rendered = renderApp(route);
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    return { ...rendered, user };
  }

  function seedPrivateData(queryClient: ReturnType<typeof renderApp>["queryClient"]) {
    act(() => {
      queryClient.setQueryData(privateKey, ["tajna"]);
    });
  }

  async function expectLogin(notice: string | null) {
    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    if (notice === null) {
      expect(screen.queryByRole("status")).not.toBeInTheDocument();
    } else {
      expect(screen.getAllByRole("status")).toHaveLength(1);
      expect(screen.getByRole("status")).toHaveTextContent(notice);
    }
    expect(screen.queryByText(/Dobro došli/)).not.toBeInTheDocument();
  }

  async function fillVoluntaryChange(user: ReturnType<typeof userEvent.setup>) {
    await user.type(await screen.findByLabelText("Trenutna lozinka"), "Trenutna1!");
    await user.type(screen.getByLabelText("Nova lozinka"), "NovaLozinka7#");
    await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
    await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
  }

  describe("confirmed loss", () => {
    it("handles two simultaneous 401 answers with one clear, one navigation and one notice", async () => {
      const { queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      seedPrivateData(queryClient);
      server.state.revoked = true;
      const clear = vi.spyOn(queryClient, "clear");

      await act(async () => {
        await Promise.allSettled([
          queryClient.fetchQuery({ queryKey: ["a"], queryFn: () => api.get("/application/access") }),
          queryClient.fetchQuery({ queryKey: ["b"], queryFn: () => api.get("/application/access") }),
        ]);
      });

      await expectLogin(loginNotices.sessionExpired);
      // One clear at the loss, one more after the private pages unmounted.
      expect(clear).toHaveBeenCalledTimes(2);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("does not let a response that arrives after the loss repopulate the cache", async () => {
      const { queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      let deliver: () => void = () => {};
      server.on("get /late-records", (config) => new Promise<AxiosResponse>((resolve) => {
        deliver = () => void reply(config, { status: 200, data: ["kasni podatak"] }).then(resolve);
      }));
      let late: Promise<unknown> = Promise.resolve();
      act(() => {
        late = queryClient
          .fetchQuery({ queryKey: privateKey, queryFn: async () => (await api.get("/late-records")).data })
          .catch(() => undefined);
      });
      server.state.revoked = true;

      await act(async () => {
        await api.get("/application/access").catch(() => undefined);
      });
      await expectLogin(loginNotices.sessionExpired);
      await act(async () => {
        deliver();
        await late;
      });

      expect(queryClient.getQueryData(privateKey)).toBeUndefined();
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("treats a 401 on the private access check as session loss, not as an access alert", async () => {
      server = createSessionServer();
      server.on("get /application/access", (config) => reply(config, { status: 401 }));
      api.defaults.adapter = server.adapter;
      renderApp("/");

      await expectLogin(loginNotices.sessionExpired);
      expect(screen.queryByText("Privatni sadržaj trenutno nije dostupan.")).not.toBeInTheDocument();
    });

    it("treats a 401 on the mandatory password change as session loss", async () => {
      const { user } = await start("/promena-lozinke", { requiresPasswordChange: true });
      server.on("post /auth/mandatory-password-change", (config) => reply(config, { status: 401 }));

      await user.type(await screen.findByLabelText("Nova lozinka"), "NovaLozinka7#");
      await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));

      await expectLogin(loginNotices.sessionExpired);
      expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("removes identity, private data and unsaved forms and carries nothing into the next sign-in", async () => {
      const { queryClient, user } = await start("/lozinka");
      seedPrivateData(queryClient);
      await user.type(await screen.findByLabelText("Trenutna lozinka"), "NacrtUnosa1!");
      server.state.revoked = true;

      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
      });

      await expectLogin(loginNotices.sessionExpired);
      expect(screen.queryByDisplayValue("NacrtUnosa1!")).not.toBeInTheDocument();
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);

      server.on("post /auth/sign-in", (config) => reply(config, {
        status: 200,
        data: { ...testUser, firstName: "Marko", requiresPasswordChange: false, idleExpiresInSeconds: 1800, absoluteExpiresInSeconds: 28800, warningLeadSeconds: 300 },
      }));
      server.state.revoked = false;
      await user.type(screen.getByLabelText("Korisničko ime"), "operater");
      await user.type(screen.getByLabelText("Lozinka"), "Lozinka7#");
      await user.click(screen.getByRole("button", { name: "Prijavi se" }));
      expect(await screen.findByText("Dobro došli, Marko.")).toBeInTheDocument();
      expect(queryClient.getQueryData(privateKey)).toBeUndefined();
      await user.click(screen.getByRole("link", { name: "Promeni lozinku" }));
      expect(await screen.findByLabelText("Trenutna lozinka")).toHaveValue("");
    });
  });

  describe("exceptions keep their own notice and still clear everything", () => {
    it("sign-in 401 shows the uniform failure and no session notice", async () => {
      server = createSessionServer();
      server.state.revoked = true;
      server.on("post /auth/sign-in", (config) => reply(config, {
        status: 401,
        data: { code: "SIGN_IN_FAILED", message: "Prijava nije uspela. Proverite korisničko ime i lozinku." },
      }));
      api.defaults.adapter = server.adapter;
      renderApp("/login");
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });

      await user.type(await screen.findByLabelText("Korisničko ime"), "administrator");
      await user.type(screen.getByLabelText("Lozinka"), "Pogresna1!");
      await user.click(screen.getByRole("button", { name: "Prijavi se" }));

      expect(await screen.findByRole("alert")).toHaveTextContent(
        "Prijava nije uspela. Proverite korisničko ime i lozinku.",
      );
      expect(screen.queryByRole("status")).not.toBeInTheDocument();
    });

    it("sign-out 401 returns to login without a notice and clears everything", async () => {
      const { queryClient, user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      seedPrivateData(queryClient);
      server.on("post /auth/sign-out", (config) => reply(config, { status: 401 }));

      await user.click(screen.getByRole("button", { name: "Odjavi se" }));

      await expectLogin(null);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("voluntary password change 401 keeps its own notice and clears everything", async () => {
      const { queryClient, user } = await start("/lozinka");
      seedPrivateData(queryClient);
      server.on("post /auth/password-change", (config) => reply(config, { status: 401 }));

      await fillVoluntaryChange(user);

      await expectLogin(loginNotices.sessionEndedPasswordUnchanged);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("successful voluntary password change keeps its notice and clears everything", async () => {
      const { queryClient, user } = await start("/lozinka");
      seedPrivateData(queryClient);
      server.on("post /auth/password-change", (config) => reply(config, { status: 204 }));

      await fillVoluntaryChange(user);

      await expectLogin(loginNotices.passwordChanged);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });
  });

  describe("uncertain password change", () => {
    it.each([
      ["a network error", "network-error" as const],
      ["a timeout", "timeout" as const],
      ["502", { status: 502 }],
      ["503", { status: 503 }],
      ["504", { status: 504 }],
    ])("reports an unknown outcome on %s, keeps the input and sends once", async (_name, outcome) => {
      const { user } = await start("/lozinka");
      server.on("post /auth/password-change", (config) => reply(config, outcome));

      await fillVoluntaryChange(user);

      expect(await screen.findByText(passwordChangeUncertainMessage)).toHaveAttribute("role", "alert");
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("Trenutna1!");
      expect(screen.getByLabelText("Nova lozinka")).toHaveValue("NovaLozinka7#");
      expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveValue("NovaLozinka7#");
      await clock.advance(2 * 60_000);
      expect(server.calls("post", "/auth/password-change")).toBe(1);
    });

    it("reports an unknown outcome on the mandatory change too", async () => {
      const { user } = await start("/promena-lozinke", { requiresPasswordChange: true });
      server.on("post /auth/mandatory-password-change", (config) => reply(config, "timeout"));

      await user.type(await screen.findByLabelText("Nova lozinka"), "NovaLozinka7#");
      await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));

      expect(await screen.findByText(passwordChangeUncertainMessage)).toHaveAttribute("role", "alert");
      expect(screen.getByLabelText("Nova lozinka")).toHaveValue("NovaLozinka7#");
      expect(server.calls("post", "/auth/mandatory-password-change")).toBe(1);
    });

    it("says the password may have changed when a later 401 comes from another request", async () => {
      const { user } = await start("/lozinka");
      server.on("post /auth/password-change", (config) => reply(config, "network-error"));
      await fillVoluntaryChange(user);
      await screen.findByText(passwordChangeUncertainMessage);
      // The change was in fact applied: every session of the user is revoked.
      server.state.revoked = true;

      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
      });

      await expectLogin(loginNotices.sessionEndedPasswordMaybeChanged);
    });

    it("keeps the may-have-changed notice when the mandatory change and the interceptor both end the session", async () => {
      const { user, queryClient } = await start("/promena-lozinke", { requiresPasswordChange: true });
      server.on("post /auth/mandatory-password-change", (config) => reply(config, "timeout"));
      await user.type(await screen.findByLabelText("Nova lozinka"), "NovaLozinka7#");
      await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
      await screen.findByText(passwordChangeUncertainMessage);
      server.on("post /auth/mandatory-password-change", (config) => reply(config, { status: 401 }));
      const clear = vi.spyOn(queryClient, "clear");

      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));

      // The page reports the 401 as well as the interceptor; only the first call counts.
      await expectLogin(loginNotices.sessionEndedPasswordMaybeChanged);
      expect(clear).toHaveBeenCalledTimes(2);
    });

    it("says the password may have changed when the resubmitted change gets 401", async () => {
      const { user } = await start("/lozinka");
      server.on("post /auth/password-change", (config) => reply(config, "network-error"));
      await fillVoluntaryChange(user);
      await screen.findByText(passwordChangeUncertainMessage);
      server.on("post /auth/password-change", (config) => reply(config, { status: 401 }));

      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));

      await expectLogin(loginNotices.sessionEndedPasswordMaybeChanged);
    });
  });

  describe("connectivity", () => {
    it("shows a connection problem for a failed read and retries only failed reads", async () => {
      const { queryClient, user } = await start("/lozinka");
      server.on("get /records", (config) => reply(config, "network-error"));
      server.on("get /settings", (config) => reply(config, { status: 200, data: ["ok"] }));
      server.on("post /auth/password-change", (config) => reply(config, "network-error"));
      await fillVoluntaryChange(user);
      await screen.findByText(passwordChangeUncertainMessage);
      await act(async () => {
        await queryClient.fetchQuery({ queryKey: ["settings"], queryFn: async () => (await api.get("/settings")).data });
        await queryClient
          .fetchQuery({ queryKey: ["records"], queryFn: async () => (await api.get("/records")).data })
          .catch(() => undefined);
      });
      expect(await screen.findByText(connectionMessage)).toBeInTheDocument();

      server.on("get /records", (config) => reply(config, { status: 200, data: ["zapis"] }));
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));

      await waitFor(() => expect(queryClient.getQueryData(["records"])).toEqual(["zapis"]));
      expect(server.calls("get", "/records")).toBe(2);
      expect(server.calls("get", "/settings")).toBe(1);
      expect(server.calls("post", "/auth/password-change")).toBe(1);
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("Trenutna1!");
      await waitFor(() => expect(screen.queryByText(connectionMessage)).not.toBeInTheDocument());
    });

    it("does not refetch failed reads automatically when the browser comes back online", async () => {
      const { queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      server.on("get /records", (config) => reply(config, "network-error"));
      await act(async () => {
        await queryClient
          .fetchQuery({ queryKey: ["records"], queryFn: async () => (await api.get("/records")).data })
          .catch(() => undefined);
      });

      act(() => {
        window.dispatchEvent(new Event("online"));
      });
      await clock.advance(1000);

      expect(server.calls("get", "/records")).toBe(1);
      expect(createQueryClient().getDefaultOptions().queries?.refetchOnReconnect).toBe(false);
    });

    it("treats a request without an answer within the timeout as a connection problem", async () => {
      expect(requestTimeoutMs).toBe(30_000);
      const { queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      // A transport that honours the configured timeout and never answers.
      server.on("get /slow", (config) => new Promise((_resolve, reject) => {
        setTimeout(() => void reply(config, "timeout").catch(reject), config.timeout);
      }));
      act(() => {
        void queryClient
          .fetchQuery({ queryKey: ["slow"], queryFn: async () => (await api.get("/slow")).data })
          .catch(() => undefined);
      });

      await clock.advance(requestTimeoutMs - 1000);
      expect(screen.queryByText(connectionMessage)).not.toBeInTheDocument();
      await clock.advance(1000);

      expect(await screen.findByText(connectionMessage)).toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    });

    it.each([502, 503, 504])("treats %i as a connection problem without ending the session", async (status) => {
      server = createSessionServer();
      server.on("get /application/access", (config) => reply(config, { status }));
      api.defaults.adapter = server.adapter;
      renderApp("/");

      expect(await screen.findByText(connectionMessage)).toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    });

    it("treats 500 as a local failure only, without a connection notice or retry", async () => {
      server = createSessionServer();
      server.on("get /application/access", (config) => reply(config, { status: 500 }));
      api.defaults.adapter = server.adapter;
      renderApp("/");

      expect(await screen.findByText("Privatni sadržaj trenutno nije dostupan.")).toBeInTheDocument();
      expect(screen.queryByText(connectionMessage)).not.toBeInTheDocument();
      await clock.advance(60_000);
      expect(server.calls("get", "/application/access")).toBe(1);
    });

    it("offers a retry when the initial session check cannot reach the server", async () => {
      server = createSessionServer();
      server.state.offline = true;
      api.defaults.adapter = server.adapter;
      renderApp("/");
      const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });

      expect(await screen.findByText(connectionMessage)).toBeInTheDocument();
      server.state.offline = false;
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));

      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    });
  });
});
