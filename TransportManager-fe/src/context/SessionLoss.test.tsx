import { act, cleanup, screen, waitFor, within } from "@testing-library/react";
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
  type Reply,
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
    // Unmount first, so no render runs on the real clock with fake-clock deadlines.
    cleanup();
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

    it("keeps the loss notice and clears once when a sign-out is answered after a heartbeat 401", async () => {
      const { queryClient, user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      seedPrivateData(queryClient);
      await clock.advance(61_000);
      let answerSignOut: () => void = () => {};
      server.on("post /auth/sign-out", (config) => new Promise<AxiosResponse>((resolve) => {
        answerSignOut = () => void reply(config, { status: 204 }).then(resolve);
      }));
      // The press on the button also starts a heartbeat, which finds the session already ended.
      server.on("post /auth/session/activity", (config) => reply(config, { status: 401 }));
      const clear = vi.spyOn(queryClient, "clear");

      await user.click(screen.getByRole("button", { name: "Odjavi se" }));
      await expectLogin(loginNotices.sessionExpired);
      await waitFor(() => expect(server.calls("post", "/auth/sign-out")).toBe(1));
      await act(async () => answerSignOut());
      await clock.advance(1000);

      await expectLogin(loginNotices.sessionExpired);
      expect(clear).toHaveBeenCalledTimes(2);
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

      // The interceptor's report waits for the change; the page reports the change's own 401.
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

  describe("password change and a concurrent 401", () => {
    const forms = [
      {
        form: "voluntary",
        route: "/lozinka",
        options: {},
        changeKey: "post /auth/password-change",
        ownUnauthorizedNotice: loginNotices.sessionEndedPasswordUnchanged,
        async type(user: ReturnType<typeof userEvent.setup>) {
          await user.type(await screen.findByLabelText("Trenutna lozinka"), "Trenutna1!");
          await user.type(screen.getByLabelText("Nova lozinka"), "NovaLozinka7#");
          await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
        },
      },
      {
        form: "mandatory",
        route: "/promena-lozinke",
        options: { requiresPasswordChange: true },
        changeKey: "post /auth/mandatory-password-change",
        ownUnauthorizedNotice: loginNotices.sessionExpired,
        async type(user: ReturnType<typeof userEvent.setup>) {
          await user.type(await screen.findByLabelText("Nova lozinka"), "NovaLozinka7#");
          await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NovaLozinka7#");
        },
      },
    ];
    type Form = (typeof forms)[number];

    /**
     * The change commits on arrival (every session of the user ends) and its answer is held.
     * The heartbeat started by the same press reaches the server only after that commit, so
     * its 401 arrives first.
     */
    function holdChangeAfterCommit(changeKey: string) {
      const held: { release: (outcome: Reply) => void } = { release: () => {} };
      let committed: () => void = () => {};
      const commit = new Promise<void>((resolve) => {
        committed = resolve;
      });
      server.on(changeKey, (config) => new Promise<AxiosResponse>((resolve, reject) => {
        server.state.revoked = true;
        held.release = (outcome) => void reply(config, outcome).then(resolve, reject);
        committed();
      }));
      server.on("post /auth/session/activity", async (config) => {
        await commit;
        return server.handle(config);
      });
      return held;
    }

    const sessionRequests = () =>
      server.calls("get", "/auth/session")
      + server.calls("get", "/auth/antiforgery")
      + server.calls("post", "/auth/session/activity");

    /** Submits with a press that also starts a heartbeat, and waits for its 401. */
    async function submitWithConcurrentLoss(
      { route, options, changeKey, type }: Form,
      { beforeSubmit = 61_000, prepare }: { beforeSubmit?: number; prepare?: () => Promise<void> } = {},
    ) {
      const { queryClient, user } = await start(route, options);
      seedPrivateData(queryClient);
      await type(user);
      await prepare?.();
      // The heartbeat from typing has settled; the next press renews again.
      await clock.advance(beforeSubmit);
      const held = holdChangeAfterCommit(changeKey);
      const clear = vi.spyOn(queryClient, "clear");

      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
      await waitFor(() =>
        expect(server.requests("post", "/auth/session/activity").at(-1)?.status).toBe(401),
      );
      return { queryClient, user, held, clear };
    }

    async function expectHiddenWithoutRequests(user: ReturnType<typeof userEvent.setup>) {
      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      expect(check).toHaveTextContent("Provera sesije...");
      expect(within(check).queryByRole("button")).not.toBeInTheDocument();
      expect(check).not.toHaveTextContent("Veza sa serverom");
      const content = screen.getByLabelText("Nova lozinka").closest(".session-content");
      expect(content).toHaveAttribute("inert");
      expect(content).toHaveAttribute("aria-hidden", "true");
      expect(screen.getByLabelText("Nova lozinka")).toHaveValue("NovaLozinka7#");
      expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();

      // Nothing else asks the server about the session until the change settles.
      const before = sessionRequests();
      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
        window.dispatchEvent(new Event("online"));
      });
      await user.click(screen.getByRole("heading", { name: "Provera sesije" }));
      // The change stays held well within the 30 s request timeout.
      await clock.advance(10_000);
      expect(sessionRequests()).toBe(before);
    }

    /** Asserts after the change and everything it started have settled. */
    async function expectSingleClear(notice: string, clear: ReturnType<typeof vi.spyOn>, queryClient: ReturnType<typeof renderApp>["queryClient"]) {
      await expectLogin(notice);
      await clock.advance(5000);
      await expectLogin(notice);
      // One clear at the loss, one more after the private pages unmounted.
      expect(clear).toHaveBeenCalledTimes(2);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    }

    it.each(forms)(
      "$form: hides content at the heartbeat 401 and shows the password-changed notice after the 204",
      async (form) => {
        const { held, clear, queryClient, user } = await submitWithConcurrentLoss(form);

        await expectHiddenWithoutRequests(user);

        await act(async () => held.release({ status: 204 }));
        await expectSingleClear(loginNotices.passwordChanged, clear, queryClient);

        // Nothing carries over to the next sign-in.
        server.on("post /auth/sign-in", (config) => reply(config, {
          status: 200,
          data: { ...testUser, firstName: "Marko", requiresPasswordChange: false, idleExpiresInSeconds: 1800, absoluteExpiresInSeconds: 28800, warningLeadSeconds: 300 },
        }));
        server.state.revoked = false;
        await user.type(screen.getByLabelText("Korisničko ime"), "operater");
        await user.type(screen.getByLabelText("Lozinka"), "Lozinka7#");
        await user.click(screen.getByRole("button", { name: "Prijavi se" }));
        expect(await screen.findByText("Dobro došli, Marko.")).toBeInTheDocument();
        expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
        expect(queryClient.getQueryData(privateKey)).toBeUndefined();
      },
    );

    it.each(forms.flatMap((form) => [
      { ...form, outcome: { status: 400, data: { code: "PASSWORD_UNCHANGED", message: "Odbijeno." } } as Reply, result: "400", notice: loginNotices.sessionExpired },
      { ...form, outcome: { status: 500 } as Reply, result: "500", notice: loginNotices.sessionExpired },
      { ...form, outcome: "network-error" as Reply, result: "a network error", notice: loginNotices.sessionEndedPasswordMaybeChanged },
      { ...form, outcome: "timeout" as Reply, result: "a timeout", notice: loginNotices.sessionEndedPasswordMaybeChanged },
      { ...form, outcome: { status: 401 } as Reply, result: "its own 401", notice: form.ownUnauthorizedNotice },
    ]))(
      "$form: ends the session once after the change fails with $result",
      async ({ outcome, notice, ...form }) => {
        const { held, clear, queryClient, user } = await submitWithConcurrentLoss(form);
        await expectHiddenWithoutRequests(user);

        await act(async () => held.release(outcome));

        await expectSingleClear(notice, clear, queryClient);
      },
    );

    it("sends no renewal for a press after the throttle window while a re-check's 401 waits", async () => {
      const [voluntary] = forms;
      const { queryClient, user } = await start(voluntary.route, voluntary.options);
      await voluntary.type(user);
      // Still inside the throttle window of the typing heartbeat, so the submit press renews nothing.
      await clock.advance(45_000);
      const held = holdChangeAfterCommit(voluntary.changeKey);
      const clear = vi.spyOn(queryClient, "clear");
      await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
      await waitFor(() => expect(server.state.revoked).toBe(true));
      expect(server.calls("post", "/auth/session/activity")).toBe(1);

      // The 401 comes from a passive re-check.
      act(() => {
        document.dispatchEvent(new Event("visibilitychange"));
      });
      await waitFor(() => expect(server.requests("get", "/auth/session").at(-1)?.status).toBe(401));
      expect(await screen.findByRole("alertdialog", { name: "Provera sesije" })).toHaveTextContent("Provera sesije...");
      const before = sessionRequests();

      // Past the throttle window, so this press reaches the renewal, which must send nothing.
      // The change is held about 20 s in total, within the 30 s request timeout.
      await clock.advance(16_000);
      await user.click(screen.getByRole("heading", { name: "Provera sesije" }));
      await clock.advance(2000);
      expect(sessionRequests()).toBe(before);

      await act(async () => held.release({ status: 204 }));
      await expectSingleClear(loginNotices.passwordChanged, clear, queryClient);
    });

    it("shows neither connection text nor Retry while waiting, even after an earlier connection notice", async () => {
      const [voluntary] = forms;
      const { held, clear, queryClient, user } = await submitWithConcurrentLoss(voluntary, {
        async prepare() {
          server.state.offline = true;
          act(() => {
            document.dispatchEvent(new Event("visibilitychange"));
          });
          expect(await screen.findByText(connectionMessage)).toBeInTheDocument();
          server.state.offline = false;
        },
      });

      // Holds the change 10 s, within the 30 s request timeout.
      await expectHiddenWithoutRequests(user);

      await act(async () => held.release({ status: 204 }));
      await expectSingleClear(loginNotices.passwordChanged, clear, queryClient);
    });

    it("shows no warning when the idle warning point passes while the loss waits", async () => {
      const [voluntary] = forms;
      // The typing heartbeat moved the idle deadline 30 minutes ahead; the submit comes 5 s
      // before its warning point, 5 minutes earlier.
      const { held, clear, queryClient, user } = await submitWithConcurrentLoss(voluntary, {
        beforeSubmit: 25 * 60_000 - 5000,
      });

      // Holds the change 10 s, past the warning point and within the 30 s request timeout.
      await expectHiddenWithoutRequests(user);
      expect(screen.queryByRole("alertdialog", { name: "Sesija uskoro ističe zbog neaktivnosti" })).not.toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: "Provera sesije" })).toBeInTheDocument();

      await act(async () => held.release({ status: 204 }));
      await expectSingleClear(loginNotices.passwordChanged, clear, queryClient);
    });

    it("handles a 401 at once when no password change is in flight", async () => {
      const { user, queryClient } = await start("/lozinka");
      server.on("post /auth/password-change", (config) => reply(config, { status: 500 }));
      await fillVoluntaryChange(user);
      expect(await screen.findByRole("alert")).toHaveTextContent("Lozinka nije promenjena");
      await clock.advance(61_000);
      server.state.revoked = true;
      const clear = vi.spyOn(queryClient, "clear");

      await user.click(screen.getByRole("heading", { name: "Promena lozinke" }));

      await expectLogin(loginNotices.sessionExpired);
      expect(clear).toHaveBeenCalledTimes(2);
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
