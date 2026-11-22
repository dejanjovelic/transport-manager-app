import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse } from "axios";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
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

const minute = 60_000;
const idleWarningTitle = "Sesija uskoro ističe zbog neaktivnosti";
const absoluteWarningTitle = "Sesija uskoro ističe";
const shortProfile = { idleSeconds: 180, absoluteSeconds: 480, warningLeadSeconds: 60 };
const connectionNotice = "Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo.";
const continuationUnreachable = "Sesija nije produžena jer server nije dostupan. Pokušajte ponovo.";
const continuationServerError = "Sesija nije produžena zbog greške na serveru. Pokušajte ponovo.";
const checkUnreachable =
  "Veza sa serverom nije dostupna, pa nije moguće proveriti da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.";
const checkServerError =
  "Server trenutno ne može da potvrdi da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.";
const serverErrors = [500, 400, 403];
const connectivityFailures: { failure: string; outcome: Reply }[] = [
  { failure: "no response", outcome: "network-error" },
  { failure: "a timeout", outcome: "timeout" },
  { failure: "502", outcome: { status: 502 } },
  { failure: "503", outcome: { status: 503 } },
  { failure: "504", outcome: { status: 504 } },
];

describe("session lifetime", () => {
  const originalAdapter = api.defaults.adapter;
  let clock: ReturnType<typeof installTestClock>;
  let server: ReturnType<typeof createSessionServer>;
  const observers: MutationObserver[] = [];

  beforeEach(() => {
    clock = installTestClock();
  });

  afterEach(() => {
    observers.splice(0).forEach((observer) => observer.disconnect());
    api.defaults.adapter = originalAdapter;
    clock.uninstall();
    vi.restoreAllMocks();
  });

  /** Counts every insertion and removal of matching elements, even ones no later query sees. */
  function watch(matches: (element: Element) => boolean) {
    let inserted = 0;
    let removed = 0;
    const count = (nodes: NodeList) =>
      Array.from(nodes).filter(
        (node) =>
          node instanceof Element && (matches(node) || Array.from(node.querySelectorAll("*")).some(matches)),
      ).length;
    const record = (records: MutationRecord[]) => {
      for (const mutation of records) {
        inserted += count(mutation.addedNodes);
        removed += count(mutation.removedNodes);
      }
    };
    const observer = new MutationObserver(record);
    observer.observe(document.body, { childList: true, subtree: true });
    observers.push(observer);
    return {
      inserted: () => {
        record(observer.takeRecords());
        return inserted;
      },
      removed: () => {
        record(observer.takeRecords());
        return removed;
      },
    };
  }
  const isWarningDialog = (element: Element) => element.classList.contains("session-warning");
  const isConnectionText = (element: Element) =>
    element.tagName === "P" && (element.textContent ?? "").includes("nije moguće proveriti");
  const isRetryButton = (element: Element) =>
    element.tagName === "BUTTON" && element.textContent === "Pokušaj ponovo";

  async function start(route = "/", options: SessionServerOptions = {}) {
    server = createSessionServer(options);
    api.defaults.adapter = server.adapter;
    const rendered = renderApp(route);
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    return { ...rendered, user };
  }

  const warning = () => screen.queryByRole("alertdialog");
  const fireDocumentEvent = (type: string) =>
    act(() => {
      document.dispatchEvent(new Event(type));
    });
  const fireWindowEvent = (type: string) =>
    act(() => {
      window.dispatchEvent(new Event(type));
    });

  describe("warnings", () => {
    it("shows the idle warning with a countdown five minutes before idle expiry", async () => {
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();

      await clock.advance(25 * minute - 2000);
      expect(warning()).not.toBeInTheDocument();

      await clock.advance(2000);
      const dialog = await screen.findByRole("alertdialog", { name: idleWarningTitle });
      expect(dialog).toHaveTextContent(
        /Sesija će isteći za 0[45]:\d\d\. Da biste nastavili rad, kliknite na dugme Nastavi sesiju\./,
      );
      expect(screen.getByRole("button", { name: "Nastavi sesiju" })).toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();

      const before = dialog.textContent;
      await clock.advance(10_000);
      expect(screen.getByRole("alertdialog").textContent).not.toBe(before);
    });

    it("uses the server's warning lead for both the idle and the absolute warning", async () => {
      // Idle 3 min, absolute 8 min, warning 60 s: a hard-coded 300 s lead would warn at once.
      const { user } = await start("/", {
        idleSeconds: 180,
        absoluteSeconds: 480,
        warningLeadSeconds: 60,
      });
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();

      await clock.advance(118_000);
      expect(warning()).not.toBeInTheDocument();
      await clock.advance(2000);
      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();

      // Continue, then keep working until renewal is capped at the absolute deadline.
      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));
      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      for (const at of [200_000, 300_000, 400_000]) {
        await clock.advance(at - server.elapsed());
        await user.click(document.body);
      }

      // Absolute deadline at 480 s: nothing at 418 s, the absolute warning at 420 s.
      await clock.advance(418_000 - server.elapsed());
      expect(warning()).not.toBeInTheDocument();
      await clock.advance(2000);
      const dialog = await screen.findByRole("alertdialog", { name: absoluteWarningTitle });
      expect(dialog).toHaveTextContent(
        /Najduže dozvoljeno trajanje sesije ističe za 0[01]:\d\d\. Sačuvajte svoj rad\. Sesiju nije moguće produžiti/,
      );
      expect(screen.queryByRole("button", { name: "Nastavi sesiju" })).not.toBeInTheDocument();
    });

    it("never offers continuation when the idle deadline is capped at the absolute one", async () => {
      // Idle 30 min, absolute 31 min: the only warning is the absolute one.
      await start("/", { idleSeconds: 30 * 60, absoluteSeconds: 31 * 60, warningLeadSeconds: 5 * 60 });
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();

      await clock.advance(26 * minute);

      expect(await screen.findByRole("alertdialog", { name: absoluteWarningTitle })).toBeInTheDocument();
      expect(screen.queryByRole("button", { name: "Nastavi sesiju" })).not.toBeInTheDocument();
    });

    it("keeps counting down across navigation instead of restarting from cached seconds", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(26 * minute);
      expect(await screen.findByRole("alertdialog")).toHaveTextContent(/isteći za 0[34]:\d\d/);

      await user.click(screen.getByRole("link", { name: "Promeni lozinku" }));

      expect(await screen.findByRole("heading", { name: "Promena lozinke" })).toBeInTheDocument();
      expect(screen.getByRole("alertdialog")).toHaveTextContent(/isteći za 0[34]:\d\d/);
    });

    it("also guards the restricted session of the mandatory password change", async () => {
      await start("/promena-lozinke", { requiresPasswordChange: true });
      expect(
        await screen.findByRole("heading", { name: "Promena lozinke je obavezna" }),
      ).toBeInTheDocument();

      await clock.advance(25 * minute);

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
    });
  });

  describe("continuation", () => {
    it("renews only through the explicit Continue action and hides the warning", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog", { name: idleWarningTitle });

      // Activity while the warning is visible does not continue the session.
      await user.click(document.body);
      expect(server.calls("post", "/auth/session/activity")).toBe(0);

      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      expect(server.calls("post", "/auth/session/activity")).toBe(1);
      await clock.advance(24 * minute);
      expect(warning()).not.toBeInTheDocument();
    });

    it("applies confirmed loss when continuation reaches the server after the session ended", async () => {
      const { user, queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog");
      server.state.revoked = true;

      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("keeps the warning and does not resend when continuation cannot reach the server", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog");
      server.state.offline = true;

      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      expect(
        await screen.findByText("Sesija nije produžena jer server nije dostupan. Pokušajte ponovo."),
      ).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
      const attempts = server.calls("get", "/auth/antiforgery");
      await clock.advance(2 * minute);
      expect(server.calls("get", "/auth/antiforgery")).toBe(attempts);
    });
  });

  describe("other tabs", () => {
    it("shows no warning when another tab renewed the session", async () => {
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(24 * minute);
      server.renewElsewhere();
      const checks = server.calls("get", "/auth/session");

      await clock.advance(1 * minute + 2000);

      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 1));
      expect(warning()).not.toBeInTheDocument();
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    it("removes a visible warning when the tab becomes visible after a renewal elsewhere", async () => {
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog");
      server.renewElsewhere();

      fireDocumentEvent("visibilitychange");

      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    it("still warns from the local deadline when the check before the warning fails", async () => {
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await clock.advance(24 * minute);
      server.state.offline = true;

      await clock.advance(1 * minute + 2000);

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(
        screen.getByText("Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo."),
      ).toBeInTheDocument();
    });
  });

  describe("local deadline", () => {
    it("hides but keeps private content and unsaved input until the server answers", async () => {
      const { user } = await start("/lozinka");
      await user.type(await screen.findByLabelText("Trenutna lozinka"), "NacrtUnosa1!");
      server.state.offline = true;

      await clock.advance(31 * minute);

      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      expect(check).toHaveTextContent(
        "Veza sa serverom nije dostupna, pa nije moguće proveriti da li je sesija i dalje važeća. Sadržaj je privremeno skriven, a nesačuvani podaci su zadržani.",
      );
      const content = screen.getByLabelText("Trenutna lozinka").closest(".session-content");
      expect(content).toHaveAttribute("aria-hidden", "true");
      expect(content).toHaveAttribute("inert");
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("NacrtUnosa1!");

      // Waiting with the check screen open does not re-check on its own.
      const checks = server.calls("get", "/auth/session");
      await clock.advance(5 * minute);
      expect(server.calls("get", "/auth/session")).toBe(checks);

      // Interaction on the check screen does not renew (the throttle window has long passed).
      const renewalAttempts = () =>
        server.calls("get", "/auth/antiforgery") + server.calls("post", "/auth/session/activity");
      const attemptsBefore = renewalAttempts();
      await user.click(screen.getByRole("heading", { name: "Provera sesije" }));
      await user.keyboard("x");
      expect(renewalAttempts()).toBe(attemptsBefore);

      // Another tab kept the session alive; the server confirms it is valid.
      server.state.offline = false;
      server.renewElsewhere();
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));

      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: "Provera sesije" })).not.toBeInTheDocument(),
      );
      // Retry asked the server passively; nothing renewed the session.
      expect(renewalAttempts()).toBe(attemptsBefore);
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("NacrtUnosa1!");
      expect(screen.getByLabelText("Trenutna lozinka").closest(".session-content")).not.toHaveAttribute(
        "aria-hidden",
      );
    });

    it("evaluates the answer to Retry at the time it arrives and shows the warning it falls into", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      server.state.offline = true;
      await clock.advance(31 * minute);
      await screen.findByRole("button", { name: "Pokušaj ponovo" });
      // Longer than the warning lead since the screen last evaluated the deadlines.
      await clock.advance(10 * minute);

      // Another tab renewed the session, which now has two minutes left.
      server.state.offline = false;
      server.renewElsewhere();
      server.state.idleExpiresAt = Date.now() + 2 * minute;
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toHaveTextContent(
        /isteći za 0[12]:\d\d/,
      );
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    it("waits without a busy loop once every deadline has passed and the server is unreachable", async () => {
      // Idle capped at the absolute deadline: at 31 minutes nothing remains to wait for.
      await start("/", { idleSeconds: 30 * 60, absoluteSeconds: 31 * 60, warningLeadSeconds: 5 * 60 });
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      // A clock that moves on every read, like performance.now(), keeps a timer that
      // reschedules itself alive instead of letting React skip an unchanged update.
      clock.tickOnEveryRead();
      server.state.offline = true;
      await clock.advance(31 * minute + 1000);
      await screen.findByRole("button", { name: "Pokušaj ponovo" });
      const readsAtExpiry = clock.reads();

      // Each step lets React commit what the timers queued.
      for (let second = 0; second < 300; second += 1) {
        await clock.advance(1000);
      }

      // Only the wake check reads the clock: two reads every five seconds.
      expect(clock.reads() - readsAtExpiry).toBeLessThanOrEqual(150);
      expect(screen.getByRole("alertdialog", { name: "Provera sesije" })).toBeInTheDocument();
    });

    it("clears everything when the server confirms expiry at the local deadline", async () => {
      const { queryClient } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      act(() => {
        queryClient.setQueryData(["private-records"], ["tajna"]);
      });

      await clock.advance(31 * minute);

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
      expect(screen.queryByText(/Dobro došli/)).not.toBeInTheDocument();
      expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    });

    it("re-checks only on retry, reconnect and visibility, one check at a time", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      server.state.offline = true;
      await clock.advance(31 * minute);
      await screen.findByRole("button", { name: "Pokušaj ponovo" });
      const afterZero = server.calls("get", "/auth/session");

      await clock.advance(10 * minute);
      expect(server.calls("get", "/auth/session")).toBe(afterZero);

      fireWindowEvent("online");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(afterZero + 1));
      fireDocumentEvent("visibilitychange");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(afterZero + 2));
      await user.click(await screen.findByRole("button", { name: "Pokušaj ponovo" }));
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(afterZero + 3));

      // While a check hangs, further triggers join it instead of sending more.
      let release: () => void = () => {};
      server.state.offline = false;
      server.on("get /auth/session", (config) => new Promise((_resolve, reject) => {
        release = () => reject(Object.assign(new Error("Network Error"), { isAxiosError: true, config }));
      }));
      fireWindowEvent("online");
      fireDocumentEvent("visibilitychange");
      fireWindowEvent("online");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(afterZero + 4));
      await clock.advance(1000);
      expect(server.calls("get", "/auth/session")).toBe(afterZero + 4);
      act(() => release());
    });
  });

  describe("activity", () => {
    it("renews on the first interaction after each throttle window and not otherwise", async () => {
      const listeners = vi.spyOn(document, "addEventListener");
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      await waitFor(() =>
        expect(listeners).toHaveBeenCalledWith("pointerdown", expect.any(Function), true),
      );

      await user.click(document.body);
      expect(server.calls("post", "/auth/session/activity")).toBe(1);

      await clock.advance(30_000);
      await user.keyboard("a");
      expect(server.calls("post", "/auth/session/activity")).toBe(1);

      await clock.advance(31_000);
      await user.click(document.body);
      expect(server.calls("post", "/auth/session/activity")).toBe(2);

      await clock.advance(10 * minute);
      expect(server.calls("post", "/auth/session/activity")).toBe(2);
    });

    it("does not renew on an open tab, passive refetch or programmatic navigation", async () => {
      const { queryClient } = await start("/nepostojeca-stranica");
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      const accessChecks = server.calls("get", "/application/access");

      await act(async () => {
        await queryClient.refetchQueries();
      });
      await clock.advance(20 * minute);

      expect(server.calls("get", "/application/access")).toBe(accessChecks + 1);
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    it("treats a heartbeat connectivity failure as a connection problem without retrying it", async () => {
      const { user } = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      server.state.offline = true;

      await user.click(document.body);

      expect(
        await screen.findByText("Veza sa serverom nije dostupna. Proverite vezu i pokušajte ponovo."),
      ).toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
      const attempts = server.calls("get", "/auth/antiforgery");
      await clock.advance(5 * minute);
      expect(server.calls("get", "/auth/antiforgery")).toBe(attempts);
    });
  });

  describe("server errors", () => {
    const signedIn = async () => {
      const listeners = vi.spyOn(document, "addEventListener");
      const rendered = await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      // A press counts as activity only once the monitor listens for it.
      await waitFor(() =>
        expect(listeners).toHaveBeenCalledWith("pointerdown", expect.any(Function), true),
      );
      return rendered;
    };
    const failWith = (key: string, outcome: Reply) =>
      server.on(key, (config) => reply(config, outcome));
    const lastStatus = (method: string, url: string) => server.requests(method, url).at(-1)?.status;

    it.each(serverErrors)("shows nothing and does not retry when a heartbeat fails with %i", async (status) => {
      const { user } = await signedIn();
      failWith("post /auth/session/activity", { status });

      await user.click(document.body);
      await waitFor(() => expect(lastStatus("post", "/auth/session/activity")).toBe(status));
      await clock.advance(5 * minute);

      expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
      expect(server.calls("post", "/auth/session/activity")).toBe(1);
    });

    it.each(serverErrors)("keeps the session without a notice when a passive re-check fails with %i", async (status) => {
      await signedIn();
      failWith("get /auth/session", { status });
      const checks = server.calls("get", "/auth/session");

      fireDocumentEvent("visibilitychange");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 1));
      fireWindowEvent("online");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 2));
      await clock.advance(5 * minute);

      expect(lastStatus("get", "/auth/session")).toBe(status);
      expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
      expect(server.calls("get", "/auth/session")).toBe(checks + 2);
    });

    it.each(serverErrors)("still warns from the local deadline when the check before the warning fails with %i", async (status) => {
      await signedIn();
      await clock.advance(24 * minute);
      failWith("get /auth/session", { status });

      await clock.advance(1 * minute + 2000);

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(lastStatus("get", "/auth/session")).toBe(status);
      expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument();
    });

    it("removes the connection notice when the next session request reaches a failing server", async () => {
      const { user } = await signedIn();
      server.state.offline = true;
      await user.click(document.body);
      expect(await screen.findByText(connectionNotice)).toBeInTheDocument();

      server.state.offline = false;
      failWith("get /auth/session", { status: 500 });
      fireDocumentEvent("visibilitychange");

      await waitFor(() => expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument());
      expect(lastStatus("get", "/auth/session")).toBe(500);
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    });

    it.each(serverErrors)("keeps the warning open with a server message when continuation fails with %i", async (status) => {
      const { user } = await signedIn();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog", { name: idleWarningTitle });
      failWith("post /auth/session/activity", { status });

      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      expect(await screen.findByText(continuationServerError)).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(screen.queryByText(continuationUnreachable)).not.toBeInTheDocument();
      expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument();
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();

      // The user can try again; a successful renewal removes the message and the warning.
      server.off("post /auth/session/activity");
      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      expect(screen.queryByText(continuationServerError)).not.toBeInTheDocument();
      expect(server.calls("post", "/auth/session/activity")).toBe(2);
    });

    it.each(connectivityFailures)("still reports the connection when continuation fails with $failure", async ({ outcome }) => {
      const { user } = await signedIn();
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog", { name: idleWarningTitle });
      failWith("post /auth/session/activity", outcome);

      await user.click(screen.getByRole("button", { name: "Nastavi sesiju" }));

      expect(await screen.findByText(continuationUnreachable)).toBeInTheDocument();
      expect(screen.queryByText(continuationServerError)).not.toBeInTheDocument();
      expect(screen.getByText(connectionNotice)).toBeInTheDocument();
      expect(screen.getByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
    });

    /**
     * Holds the answer to the first renewal until released; any other renewal, and every
     * renewal after the release, is answered as usual.
     */
    function holdFirstRenewal() {
      const held: { release: () => void } = { release: () => {} };
      let holding = false;
      server.on("post /auth/session/activity", (config) => {
        if (holding) {
          return server.handle(config);
        }
        holding = true;
        return new Promise<AxiosResponse>((resolve, reject) => {
          held.release = () => {
            server.off("post /auth/session/activity");
            server.handle(config).then(resolve, reject);
          };
        });
      });
      return held;
    }

    /** Reaches local zero on the password page with unsaved input; the check at zero fails. */
    async function failAtZero(outcome: Reply) {
      const listeners = vi.spyOn(document, "addEventListener");
      const { user } = await start("/lozinka");
      const renewal = holdFirstRenewal();
      const input = await screen.findByLabelText("Trenutna lozinka");
      // Typing counts as activity only once the monitor listens for it.
      await waitFor(() =>
        expect(listeners).toHaveBeenCalledWith("pointerdown", expect.any(Function), true),
      );
      await user.type(input, "NacrtUnosa1!");
      // The renewed deadlines must be applied before the clock moves: released inside act,
      // React renders them and replaces the monitor's timer before act returns.
      await waitFor(() => expect(server.calls("post", "/auth/session/activity")).toBe(1));
      await act(async () => renewal.release());
      await clock.advance(26 * minute);
      await screen.findByRole("alertdialog", { name: idleWarningTitle });
      failWith("get /auth/session", outcome);
      await clock.advance(5 * minute);
      return user;
    }

    it.each(serverErrors)("explains a server error at local zero, keeps the input and checks only on request (%i)", async (status) => {
      const user = await failAtZero({ status });

      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      await waitFor(() => expect(check).toHaveTextContent(checkServerError));
      expect(check).not.toHaveTextContent("Veza sa serverom nije dostupna");
      expect(within(check).getByRole("button", { name: "Pokušaj ponovo" })).toBeInTheDocument();
      const content = screen.getByLabelText("Trenutna lozinka").closest(".session-content");
      expect(content).toHaveAttribute("inert");
      expect(content).toHaveAttribute("aria-hidden", "true");
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("NacrtUnosa1!");
      expect(screen.queryByText(connectionNotice)).not.toBeInTheDocument();

      // No automatic follow-up; Retry, online and visibility send one check each.
      const checks = server.calls("get", "/auth/session");
      await clock.advance(5 * minute);
      expect(server.calls("get", "/auth/session")).toBe(checks);
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 1));
      fireWindowEvent("online");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 2));
      fireDocumentEvent("visibilitychange");
      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 3));
      await clock.advance(1 * minute);
      expect(server.calls("get", "/auth/session")).toBe(checks + 3);
      expect(await screen.findByText(checkServerError)).toBeInTheDocument();

      // Another tab kept the session alive; the next answer restores the content.
      server.off("get /auth/session");
      server.renewElsewhere();
      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));

      await waitFor(() =>
        expect(screen.queryByRole("alertdialog", { name: "Provera sesije" })).not.toBeInTheDocument(),
      );
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("NacrtUnosa1!");
      expect(screen.getByLabelText("Trenutna lozinka").closest(".session-content")).not.toHaveAttribute("inert");
      expect(server.calls("post", "/auth/session/activity")).toBe(1);
    });

    it.each(connectivityFailures)("still reports the connection at local zero on $failure", async ({ outcome }) => {
      await failAtZero(outcome);

      const check = await screen.findByRole("alertdialog", { name: "Provera sesije" });
      await waitFor(() => expect(check).toHaveTextContent(checkUnreachable));
      expect(check).not.toHaveTextContent("Server trenutno");
      expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("NacrtUnosa1!");
    });
  });

  describe("rounded-down boundaries", () => {
    // The server decides when a request arrives and answers 50 ms later. Its real deadlines
    // lie 500 ms past the whole seconds it last reported, as the backend rounds down, so at
    // the local warning point it still answers exactly the warning lead, and at local zero it
    // still answers 200 with 0 seconds.
    async function startAtBoundary(options: SessionServerOptions) {
      const rendered = await start("/", options);
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      server.state.latencyMs = 50;
      server.roundAway(500);
      return rendered;
    }
    // One long advance is one act scope, so React would commit, and the monitor react, only
    // after it; short steps let it react close to each moment, as in a browser.
    async function advanceInSteps(ms: number, step = 50) {
      for (let done = 0; done < ms; done += step) {
        await clock.advance(Math.min(step, ms - done));
      }
    }
    const sessionChecks = () => server.requests("get", "/auth/session");
    const zeroLifetimeSession = {
      ...testUser,
      requiresPasswordChange: false,
      idleExpiresInSeconds: 0,
      absoluteExpiresInSeconds: 300,
      warningLeadSeconds: 60,
    };
    function holdSessionChecks() {
      const held: { release: () => void } = { release: () => {} };
      server.on("get /auth/session", (config) => new Promise<AxiosResponse>((resolve, reject) => {
        held.release = () => {
          server.off("get /auth/session");
          server.handle(config).then(resolve, reject);
        };
      }));
      return held;
    }

    it("checks once at the idle warning point when the server answers exactly the warning lead", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(118_000);
      expect(warning()).not.toBeInTheDocument();
      const before = sessionChecks().length;
      const dialogs = watch(isWarningDialog);

      await advanceInSteps(3000);

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      await advanceInSteps(5000);
      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(1);
      expect(checks[0]).toMatchObject({ status: 200, data: { idleExpiresInSeconds: 60, warningLeadSeconds: 60 } });
      expect(dialogs.inserted()).toBe(1);
      expect(dialogs.removed()).toBe(0);
      expect(warning()).toBeInTheDocument();
    });

    it("checks once at the absolute warning point when the server answers exactly the warning lead", async () => {
      // Idle capped at the absolute deadline: 10 minutes, warning 5 minutes before.
      await startAtBoundary({ idleSeconds: 30 * 60, absoluteSeconds: 10 * 60, warningLeadSeconds: 5 * 60 });
      await clock.advance(5 * minute - 2000);
      expect(warning()).not.toBeInTheDocument();
      const before = sessionChecks().length;
      const dialogs = watch(isWarningDialog);

      await advanceInSteps(3000);

      expect(await screen.findByRole("alertdialog", { name: absoluteWarningTitle })).toBeInTheDocument();
      await advanceInSteps(5000);
      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(1);
      expect(checks[0]).toMatchObject({ status: 200, data: { absoluteExpiresInSeconds: 300 } });
      expect(dialogs.inserted()).toBe(1);
      expect(dialogs.removed()).toBe(0);
    });

    it("re-checks a 200 with zero seconds at idle zero once, a second later, then confirms the loss", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(178_000);
      expect(screen.queryByRole("alertdialog", { name: "Provera sesije" })).not.toBeInTheDocument();
      const before = sessionChecks().length;
      const connectionTexts = watch(isConnectionText);
      const retryButtons = watch(isRetryButton);

      await advanceInSteps(4000);

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(2);
      expect(checks[0]).toMatchObject({ status: 200, data: { idleExpiresInSeconds: 0 } });
      expect(checks[1]).toMatchObject({ status: 401 });
      expect(checks[1].at - checks[0].at).toBeGreaterThanOrEqual(1000);
      expect(connectionTexts.inserted()).toBe(0);
      // The check screen said "checking" throughout; it never offered Retry.
      expect(retryButtons.inserted()).toBe(0);
    });

    it("re-checks a 200 with zero seconds at the absolute deadline once, a second later, then confirms the loss", async () => {
      await startAtBoundary({ idleSeconds: 30 * 60, absoluteSeconds: 10 * 60, warningLeadSeconds: 5 * 60 });
      await clock.advance(10 * minute - 2000);
      expect(screen.queryByRole("alertdialog", { name: "Provera sesije" })).not.toBeInTheDocument();
      const before = sessionChecks().length;
      const connectionTexts = watch(isConnectionText);
      const retryButtons = watch(isRetryButton);

      await advanceInSteps(4000);

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(2);
      expect(checks[0]).toMatchObject({
        status: 200,
        data: { idleExpiresInSeconds: 0, absoluteExpiresInSeconds: 0 },
      });
      expect(checks[1]).toMatchObject({ status: 401 });
      expect(checks[1].at - checks[0].at).toBeGreaterThanOrEqual(1000);
      expect(connectionTexts.inserted()).toBe(0);
      // The check screen said "checking" throughout; it never offered Retry.
      expect(retryButtons.inserted()).toBe(0);
    });

    it("stops after four automatic checks that all answer zero seconds and then checks only on request", async () => {
      const { user } = await startAtBoundary(shortProfile);
      await clock.advance(178_000);
      const before = sessionChecks().length;
      let answers = 0;
      server.on("get /auth/session", (config) => {
        answers += 1;
        // Bounds a loop in a broken monitor; a correct one stops long before.
        return answers > 50
          ? reply(config, { status: 401 })
          : reply(config, { status: 200, data: zeroLifetimeSession });
      });

      await advanceInSteps(10_000);

      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(4);
      for (let index = 1; index < checks.length; index += 1) {
        expect(checks[index].at - checks[index - 1].at).toBeGreaterThanOrEqual(1000);
      }
      const checkScreen = screen.getByRole("alertdialog", { name: "Provera sesije" });
      expect(within(checkScreen).getByRole("button", { name: "Pokušaj ponovo" })).toBeInTheDocument();
      // The server answered every time, so no connection problem is claimed.
      expect(checkScreen).not.toHaveTextContent("Veza sa serverom nije dostupna");
      const content = screen.getByText("Dobro došli, Petar.").closest(".session-content");
      expect(content).toHaveAttribute("inert");
      expect(content).toHaveAttribute("aria-hidden", "true");

      await clock.advance(5 * minute);
      expect(sessionChecks().length).toBe(before + 4);

      fireWindowEvent("online");
      await waitFor(() => expect(sessionChecks().length).toBe(before + 5));
      fireDocumentEvent("visibilitychange");
      await waitFor(() => expect(sessionChecks().length).toBe(before + 6));
      await user.click(await screen.findByRole("button", { name: "Pokušaj ponovo" }));
      await waitFor(() => expect(sessionChecks().length).toBe(before + 7));

      await clock.advance(1 * minute);
      expect(sessionChecks().length).toBe(before + 7);
      expect(screen.getByRole("alertdialog", { name: "Provera sesije" })).toBeInTheDocument();
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    it("does not count a server error at zero toward the four automatic checks", async () => {
      const { user } = await startAtBoundary(shortProfile);
      await clock.advance(178_000);
      const before = sessionChecks().length;
      let answers = 0;
      server.on("get /auth/session", (config) => {
        answers += 1;
        if (answers === 1) {
          return reply(config, { status: 500 });
        }
        // Bounds a loop in a broken monitor; a correct one stops long before.
        return answers > 50
          ? reply(config, { status: 401 })
          : reply(config, { status: 200, data: zeroLifetimeSession });
      });

      await advanceInSteps(4000);
      expect(sessionChecks().slice(before)).toMatchObject([{ status: 500 }]);
      expect(await screen.findByText(checkServerError)).toBeInTheDocument();

      await user.click(screen.getByRole("button", { name: "Pokušaj ponovo" }));
      await advanceInSteps(10_000);

      // The 500, Retry, then all four automatic checks for the zero answers.
      const checks = sessionChecks().slice(before);
      expect(checks).toHaveLength(6);
      expect(checks.slice(1).every((check) => check.status === 200)).toBe(true);
      const checkScreen = screen.getByRole("alertdialog", { name: "Provera sesije" });
      expect(within(checkScreen).getByRole("button", { name: "Pokušaj ponovo" })).toBeInTheDocument();
      expect(checkScreen).not.toHaveTextContent("Server trenutno");
    });

    it("never renders the warning while the check before it runs, nor when that check finds a renewal", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(118_000);
      const before = sessionChecks().length;
      const dialogs = watch(isWarningDialog);
      const held = holdSessionChecks();

      // Past the warning point, still shorter than the cap on the check.
      await advanceInSteps(3000);
      expect(sessionChecks().length).toBe(before + 1);
      expect(dialogs.inserted()).toBe(0);

      // Meanwhile the user worked in another tab.
      server.renewElsewhere();
      await act(async () => held.release());
      await advanceInSteps(10_000);

      expect(sessionChecks()[before]).toMatchObject({ status: 200 });
      expect(dialogs.inserted()).toBe(0);
      expect(warning()).not.toBeInTheDocument();
      expect(sessionChecks().length).toBe(before + 1);
    });

    it("shows the warning once when the check before it answers within the cap without a renewal", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(118_000);
      const before = sessionChecks().length;
      const dialogs = watch(isWarningDialog);
      const held = holdSessionChecks();

      await advanceInSteps(3000);
      expect(sessionChecks().length).toBe(before + 1);
      expect(dialogs.inserted()).toBe(0);

      await act(async () => held.release());

      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      await advanceInSteps(5000);
      expect(dialogs.inserted()).toBe(1);
      expect(dialogs.removed()).toBe(0);
      expect(sessionChecks().length).toBe(before + 1);
    });

    it("shows the warning from the local deadline when the check before it runs longer than five seconds", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(118_000);
      const before = sessionChecks().length;
      const held = holdSessionChecks();
      await advanceInSteps(3000);
      expect(sessionChecks().length).toBe(before + 1);
      const sentAt = sessionChecks()[before].at;

      await advanceInSteps(sentAt + 4900 - Date.now());
      expect(warning()).not.toBeInTheDocument();
      await advanceInSteps(200);

      // Long before the 30-second request timeout.
      expect(await screen.findByRole("alertdialog", { name: idleWarningTitle })).toBeInTheDocument();
      expect(Date.now() - sentAt).toBeLessThan(10_000);

      // A late answer that shows a renewal elsewhere still removes the warning.
      server.renewElsewhere();
      await act(async () => held.release());
      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      expect(sessionChecks().length).toBe(before + 1);
    });

    it("keeps an open warning through a re-check without renewal and removes it after a renewal elsewhere", async () => {
      await startAtBoundary(shortProfile);
      await clock.advance(121_000);
      await screen.findByRole("alertdialog", { name: idleWarningTitle });
      const dialogs = watch(isWarningDialog);
      const before = sessionChecks().length;

      fireDocumentEvent("visibilitychange");
      await advanceInSteps(2000);
      expect(sessionChecks().length).toBe(before + 1);
      expect(dialogs.removed()).toBe(0);
      expect(warning()).toBeInTheDocument();

      server.renewElsewhere();
      fireWindowEvent("online");
      await waitFor(() => expect(warning()).not.toBeInTheDocument());
      expect(sessionChecks().length).toBe(before + 2);
      expect(server.calls("post", "/auth/session/activity")).toBe(0);
    });

    // A dialog of one kind, told apart by its exact title (the absolute one is a prefix).
    const dialogTitled = (title: string) => (element: Element) =>
      isWarningDialog(element) && element.querySelector("h2")?.textContent === title;

    it.each([
      { gapSeconds: 0, kind: "absolute" },
      { gapSeconds: 1, kind: "absolute" },
      { gapSeconds: 59, kind: "absolute" },
      { gapSeconds: 60, kind: "idle" },
      { gapSeconds: 61, kind: "idle" },
    ])(
      "shows one $kind warning, checked once and never switched, when the absolute deadline is $gapSeconds s after the idle one",
      async ({ gapSeconds, kind }) => {
        await startAtBoundary(shortProfile);
        // The last renewal left the idle deadline this far before the absolute one; a
        // passive check brings the rounded-down values to the tab.
        server.state.idleExpiresAt = server.state.absoluteExpiresAt - gapSeconds * 1000;
        fireDocumentEvent("visibilitychange");
        await advanceInSteps(1000);
        const answer = sessionChecks().at(-1)!;
        const reported = answer.data as { idleExpiresInSeconds: number; absoluteExpiresInSeconds: number };
        expect(reported.absoluteExpiresInSeconds - reported.idleExpiresInSeconds).toBe(gapSeconds);
        const localExpiry = answer.at + server.state.latencyMs + reported.idleExpiresInSeconds * 1000;

        await clock.advance(localExpiry - 60_000 - 2000 - Date.now());
        expect(warning()).not.toBeInTheDocument();
        const before = sessionChecks().length;
        const [expectedTitle, otherTitle] =
          kind === "absolute" ? [absoluteWarningTitle, idleWarningTitle] : [idleWarningTitle, absoluteWarningTitle];
        const expected = watch(dialogTitled(expectedTitle));
        const other = watch(dialogTitled(otherTitle));

        // Through the whole warning, up to a second before expiry.
        await advanceInSteps(localExpiry - 1000 - Date.now(), 100);

        expect(sessionChecks().length).toBe(before + 1);
        expect(screen.getByRole("alertdialog", { name: expectedTitle })).toHaveTextContent(/za 00:0[012]/);
        expect(screen.queryAllByRole("button", { name: "Nastavi sesiju" })).toHaveLength(kind === "idle" ? 1 : 0);
        expect(expected.inserted()).toBe(1);
        expect(expected.removed()).toBe(0);
        expect(other.inserted()).toBe(0);

        await advanceInSteps(4000, 100);
        expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
        expect(expected.inserted()).toBe(1);
        expect(other.inserted()).toBe(0);
      },
    );
  });

  describe("sleep", () => {
    // The wake check takes its baseline in the same effect that then listens for visibility.
    const wakeCheckStarted = (listeners: ReturnType<typeof vi.spyOn>) =>
      waitFor(() => expect(listeners).toHaveBeenCalledWith("visibilitychange", expect.any(Function)));

    it("re-checks after the computer woke and keeps a still valid session", async () => {
      const listeners = vi.spyOn(document, "addEventListener");
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
      const checks = server.calls("get", "/auth/session");

      await wakeCheckStarted(listeners);
      clock.sleep(10 * minute);
      await clock.advance(6000);

      await waitFor(() => expect(server.calls("get", "/auth/session")).toBe(checks + 1));
      expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    });

    it("confirms the loss after waking past the deadline the monotonic clock missed", async () => {
      const listeners = vi.spyOn(document, "addEventListener");
      await start();
      expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();

      await wakeCheckStarted(listeners);
      clock.sleep(40 * minute);
      await clock.advance(6000);

      expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(loginNotices.sessionExpired);
    });
  });
});
