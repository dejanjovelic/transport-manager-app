import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Client } from "../api/clients";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { renderApp } from "../test/renderApp";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje klijenta u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje klijenta u listi.";
const editName = "Izmeni podatke klijenta Metalac";

const active: Client = { id: 1, name: "Metalac", city: "Bor", taxNumber: "100-123.456", isActive: true, version: 5 };

/** The two actions, with the agreed texts written out so a changed text cannot pass unnoticed. */
const deactivation = {
  verb: "deactivate",
  before: active,
  after: { ...active, isActive: false, version: 6 } as Client,
  button: "Deaktiviraj",
  buttonAfter: "Ponovo aktiviraj",
  title: "Deaktivacija klijenta",
  icon: "lucide-circle-minus",
  text: "Da li želite da deaktivirate klijenta Metalac?Klijent ostaje sačuvan i prikazuje se među neaktivnim klijentima.",
  confirm: "Deaktiviraj",
  waiting: "Deaktivacija…",
  popUp: "Klijent Metalac je deaktiviran.",
  wrongState: { code: "CLIENT_ALREADY_INACTIVE", message: "Klijent je već neaktivan." },
  genericFailure: "Klijent nije deaktiviran. Pokušajte ponovo.",
};
const reactivation: typeof deactivation = {
  verb: "reactivate",
  before: { ...active, isActive: false },
  after: { ...active, version: 6 },
  button: "Ponovo aktiviraj",
  buttonAfter: "Deaktiviraj",
  title: "Ponovna aktivacija klijenta",
  icon: "lucide-circle-check",
  text: "Klijent Metalac biće ponovo aktiviran.",
  confirm: "Aktiviraj",
  waiting: "Aktivacija…",
  popUp: "Klijent Metalac je ponovo aktiviran.",
  wrongState: { code: "CLIENT_ALREADY_ACTIVE", message: "Klijent je već aktivan." },
  genericFailure: "Klijent nije ponovo aktiviran. Pokušajte ponovo.",
};
type Action = typeof deactivation;

const actions = [["deactivate", deactivation], ["reactivate", reactivation]] as const;
const actionsPerLayout = (["wide", "narrow"] as const).flatMap((layout) =>
  actions.map(([verb, action]) => [verb, layout, action] as const),
);

/** Answers each save with the next reply in order (the last one repeats). */
async function start(action: Action, saveReplies: (Reply | Promise<Reply>)[]) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Administrator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  // A second client in the same state above the first, so a wrong row's update or focus shows.
  const items = [{ ...action.before, id: 2, name: "Bojić Trans", version: 3 }, action.before];
  server.on("get /clients", (config) =>
    reply(config, { status: 200, data: { items, page: 1, pageSize: 25, totalCount: 2, totalPages: 1 } }),
  );
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on(`post /clients/1/${action.verb}`, async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(config.data);
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/klijenti");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("button", { name: editName }, { timeout: 10_000 });
  return { server, bodies, ...rendered };
}

/** The table row or the card of Metalac. */
function record() {
  return screen.getByRole("button", { name: editName }).closest<HTMLElement>("tr, .record-card")!;
}

async function openDialog(action: Action) {
  await userEvent.click(within(record()).getByRole("button", { name: action.button }));
  return screen.getByRole("dialog", { name: action.title });
}

async function confirm(action: Action, dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: action.confirm }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: action.confirm })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("client status dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it.each(actions)("asks to %s with the agreed texts, no input, and focus on Otkaži, and sends nothing yet", async (_, action) => {
    const { bodies } = await start(action, [{ status: 200, data: action.after }]);
    expect(within(record()).getByRole("button", { name: action.button }).querySelector(`svg.${action.icon}`)).not.toBeNull();

    const dialog = await openDialog(action);

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(`.dialog__icon svg.${action.icon}`)).not.toBeNull();
    expect([...dialog.querySelectorAll("p")].map((paragraph) => paragraph.textContent).join("")).toBe(action.text);
    expect(within(dialog).queryByRole("textbox")).not.toBeInTheDocument();
    const buttons = within(dialog).getAllByRole("button");
    expect(buttons).toHaveLength(2);
    expect(buttons[0]).toHaveAccessibleName("Otkaži");
    expect(buttons[0]).toHaveFocus();
    expect(buttons[1]).toHaveAccessibleName(action.confirm);
    expect(buttons[1].classList.contains("danger")).toBe(action === deactivation);
    expect(bodies).toEqual([]);
  });

  it.each(actionsPerLayout.flatMap((row) => [["Otkaži", ...row] as const, ["Escape", ...row] as const]))(
    "%s closes the %s dialog on a %s screen with focus back on the row's button, and sends nothing",
    async (way, _, layout, action) => {
      setScreen(layout);
      const { bodies } = await start(action, [{ status: 200, data: action.after }]);
      const dialog = await openDialog(action);

      if (way === "Escape") {
        await userEvent.keyboard("{Escape}");
      } else {
        await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));
      }

      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(within(record()).getByRole("button", { name: action.button })).toHaveFocus();
      expect(bodies).toEqual([]);
      expectNoPopUp();
    },
  );

  it.each(actionsPerLayout)(
    "after a successful %s on a %s screen updates the record in place, with focus on its button under the new label",
    async (_, layout, action) => {
      setScreen(layout);
      const { server, bodies } = await start(action, [{ status: 200, data: action.after }]);
      const listReadsBefore = server.calls("get", "/clients");
      const dialog = await openDialog(action);

      await userEvent.click(within(dialog).getByRole("button", { name: action.confirm }));

      await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
      expect(within(record()).getByRole("button", { name: action.buttonAfter })).toHaveFocus();
      expect(within(record()).getAllByRole("button").map((button) => button.textContent)).toEqual(["Izmeni", action.buttonAfter]);
      expect(within(record()).getByText(action.after.isActive ? "Aktivan" : "Neaktivan")).toHaveClass("status-pill");
      const mutedClass = layout === "wide" ? "users-table__row--inactive" : "client-card--inactive";
      expect(record().classList.contains(mutedClass)).toBe(!action.after.isActive);
      expect(screen.getByRole("button", { name: editName }).hasAttribute("aria-disabled")).toBe(!action.after.isActive);
      // The other record is untouched, and the list is not read again.
      expect(screen.getByRole("button", { name: "Izmeni podatke klijenta Bojić Trans" }).hasAttribute("aria-disabled")).toBe(
        !action.before.isActive,
      );
      expect(server.calls("get", "/clients")).toBe(listReadsBefore);

      expect(bodies).toEqual([undefined]);
      const post = server.adapter.mock.calls.find(([config]) => config.method === "post");
      expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
      expect(popUpTexts()).toEqual([action.popUp]);
    },
  );

  it.each(actions)("cannot be closed or confirmed again while the %s request is in flight", async (_, action) => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start(action, [pending]);
    const dialog = await openDialog(action);
    await userEvent.click(within(dialog).getByRole("button", { name: action.confirm }));

    const waiting = within(dialog).getByRole("button", { name: action.waiting });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: action.title })).toBeInTheDocument();
    await waitFor(() => expect(bodies).toHaveLength(1));
    expectNoPopUp();

    release({ status: 200, data: action.after });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
  });

  it.each(actions)("shows the wrong-state, not-found, and unexpected failures of %s and stays open", async (_, action) => {
    await start(action, [
      { status: 400, data: action.wrongState },
      { status: 404, data: { code: "CLIENT_NOT_FOUND", message: "Klijent nije pronađen." } },
      { status: 500, data: "" },
    ]);
    const dialog = await openDialog(action);

    for (const message of [action.wrongState.message, "Klijent nije pronađen.", action.genericFailure]) {
      await confirm(action, dialog);
      expect(within(dialog).getByRole("alert").textContent).toBe(message);
    }
    expectNoPopUp();
  });

  it.each(actions)("after an unknown outcome of %s marks the list stale and adds the hint to the wrong-state message", async (_, action) => {
    const { server, queryClient } = await start(action, ["network-error", { status: 400, data: action.wrongState }]);
    const dialog = await openDialog(action);

    await confirm(action, dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    const lists = queryClient.getQueryCache().findAll({ queryKey: ["clients", "list"] });
    expect(lists.map((query) => query.state.isInvalidated)).toEqual([true]);
    expect(server.calls("post", `/clients/1/${action.verb}`)).toBe(1);

    await confirm(action, dialog);

    expect(within(dialog).getByRole("alert").textContent).toBe(action.wrongState.message + rememberedOutcomeHint);
  });
});
