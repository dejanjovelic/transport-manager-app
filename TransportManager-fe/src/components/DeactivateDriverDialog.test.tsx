import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { AxiosResponse, InternalAxiosRequestConfig } from "axios";
import { afterEach, describe, expect, it } from "vitest";
import { api } from "../api/api";
import type { Driver, DriverList } from "../api/drivers";
import { renderApp } from "../test/renderApp";
import { expectNoPopUp, popUpTexts } from "../test/popUps";
import { setScreen } from "../test/screenWidth";
import { defaultLifetime } from "../test/sessionFixtures";
import { createSessionServer, reply, testUser, type Reply } from "../test/sessionTestServer";

const reasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
const alreadyInactiveMessage = "Vozač je već neaktivan.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozača u listi.";
const genericFailureMessage = "Vozač nije deaktiviran. Pokušajte ponovo.";
const inactiveExplanation = "Neaktivan vozač se ne može menjati.";
const deactivationTooltip = "Deaktivirao: Petar Jović, 15.11.2026. Razlog: Otišao iz firme.";

const dialogTitle = "Deaktivacija vozača";

const row: Driver = {
  id: 1,
  firstName: "Marko",
  lastName: "Petrović",
  phoneNumber: "064 123 4567",
  note: null,
  currentVehicle: { id: 3, plate: "BG 253-KL" },
  isActive: true,
  deactivation: null,
  version: 4,
};

// The reply of a successful deactivation: inactive, without a vehicle, with a new version. The
// instant is midday UTC, so it is 15.11.2026. in every time zone a test machine may use.
const deactivated: Driver = {
  ...row,
  currentVehicle: null,
  isActive: false,
  deactivation: { reason: "Otišao iz firme.", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
  version: 5,
};

function list(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

type QueryClient = ReturnType<typeof renderApp>["queryClient"];

/** Answers each deactivation with the next reply in order (the last one repeats). */
async function start(saveReplies: (Reply | Promise<Reply>)[], options: { driver?: Driver } = {}) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Administrator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /drivers", (config) => reply(config, { status: 200, data: list([options.driver ?? row]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("post /drivers/1/deactivate", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(JSON.parse(config.data as string));
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozaci");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findAllByText("Petrović Marko", undefined, { timeout: 10_000 });
  // A vehicle list page and a driver picker as the vehicle page would have cached them, to see
  // whether a write marks them stale.
  rendered.queryClient.setQueryData(["vehicles", "list", { page: 1, status: "active", sort: "plate" }], {
    items: [],
    page: 1,
    pageSize: 25,
    totalCount: 0,
    totalPages: 0,
  });
  rendered.queryClient.setQueryData(["drivers", "assignable", 3], []);
  return { server, bodies, ...rendered };
}

function allStale(queryClient: QueryClient, queryKey: readonly unknown[]) {
  const queries = queryClient.getQueryCache().findAll({ queryKey });
  expect(queries.length).toBeGreaterThan(0);
  return queries.every((query) => query.state.isInvalidated);
}

async function openDialog(container: HTMLElement = document.body) {
  await userEvent.click(within(container).getByRole("button", { name: "Deaktiviraj" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

/** The table row, or on a narrow screen the card, of the only driver. */
function record() {
  return screen.getByRole("button", { name: "Izmeni podatke vozača Petrović Marko" }).closest<HTMLElement>("tr, .record-card")!;
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("deactivate driver dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as a centred dialog with the user-minus icon, the question, the vehicle hint, and focus on the reason", async () => {
    await start([{ status: 200, data: deactivated }]);

    const dialog = await openDialog();

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-user-minus")).not.toBeNull();
    expect(within(dialog).getByText(/^Da li želite/)).toHaveTextContent("Da li želite da deaktivirate vozača Petrović Marko?");
    expect(within(dialog).getByText(/Vozač ostaje sačuvan/)).toHaveTextContent(
      "Vozač će biti uklonjen sa vozila BG 253-KL. Vozač ostaje sačuvan i prikazuje se među neaktivnim vozačima.",
    );
    const reason = within(dialog).getByLabelText("Razlog deaktivacije");
    expect(reason.tagName).toBe("INPUT");
    expect(reason).toHaveValue("");
    expect(reason).toHaveFocus();
    expect(within(dialog).getAllByRole("button")).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Deaktiviraj" })).toHaveClass("danger");
  });

  it("leaves out the vehicle sentence for a driver without a vehicle", async () => {
    await start([{ status: 200, data: deactivated }], { driver: { ...row, currentVehicle: null } });

    const dialog = await openDialog();

    expect(within(dialog).getByText(/Vozač ostaje sačuvan/)).toHaveTextContent(
      /^Vozač ostaje sačuvan i prikazuje se među neaktivnim vozačima\.$/,
    );
  });

  it.each([
    ["wide", "Otkaži"],
    ["wide", "Escape"],
    ["narrow", "Otkaži"],
    ["narrow", "Escape"],
  ] as const)("on a %s screen closes on %s with focus back on Deaktiviraj, and sends nothing", async (layout, way) => {
    setScreen(layout);
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    if (way === "Escape") {
      await userEvent.keyboard("{Escape}");
    } else {
      await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));
    }

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(within(record()).getByRole("button", { name: "Deaktiviraj" })).toHaveFocus();
    expect(bodies).toEqual([]);
  });

  it("returns focus to Deaktiviraj also when the press itself did not focus it, as in Safari", async () => {
    await start([{ status: 200, data: deactivated }]);
    const button = within(record()).getByRole("button", { name: "Deaktiviraj" });
    // A bare click event, without the focus a press gives in other browsers.
    fireEvent.click(button);
    const dialog = screen.getByRole("dialog", { name: dialogTitle });

    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(button).toHaveFocus();
  });

  it("cannot be closed or confirmed again while the request is in flight", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start([pending]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao iz firme.");

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(bodies).toHaveLength(1));
    const waiting = within(dialog).getByRole("button", { name: "Deaktivacija…" });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expect(bodies).toHaveLength(1);
    expectNoPopUp();

    release({ status: 200, data: deactivated });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je deaktiviran."]);
  });

  it("refuses a blank reason and one longer than 500 characters after normalizing, without sending", async () => {
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    const reason = within(dialog).getByLabelText("Razlog deaktivacije");

    await userEvent.type(reason, "   ");
    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
    expect(await within(dialog).findByText(reasonMessage)).toHaveClass("field-error");
    expect(reason).toHaveAttribute("aria-invalid", "true");

    await userEvent.clear(reason);
    await userEvent.click(reason);
    await userEvent.paste(`${"a".repeat(250)} ${"b".repeat(250)}`);
    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));
    expect(within(dialog).getByText(reasonMessage)).toBeInTheDocument();
    expect(bodies).toEqual([]);
  });

  it("accepts exactly 500 characters after normalizing and sends the reason as typed", async () => {
    const { bodies } = await start([{ status: 200, data: deactivated }]);
    const dialog = await openDialog();
    const typed = `  ${"a".repeat(249)}   ${"b".repeat(250)}  `;
    await userEvent.click(within(dialog).getByLabelText("Razlog deaktivacije"));
    await userEvent.paste(typed);

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(bodies).toEqual([{ reason: typed }]));
  });

  it("sends the reason with the anti-forgery header, closes, updates the row in place, marks the vehicle list and pickers stale, and shows the pop-up once", async () => {
    const { server, bodies, queryClient } = await start([{ status: 200, data: deactivated }]);
    const listReadsBefore = server.calls("get", "/drivers");
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(false);
    expect(allStale(queryClient, ["drivers", "assignable"])).toBe(false);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao iz firme.");

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toEqual([{ reason: "Otišao iz firme." }]);
    const post = server.adapter.mock.calls.find(
      ([config]) => config.method === "post" && config.url === "/drivers/1/deactivate",
    );
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je deaktiviran."]);
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(true);
    expect(allStale(queryClient, ["drivers", "assignable"])).toBe(true);
    // The driver list is not read again: the row is updated from the reply.
    expect(server.calls("get", "/drivers")).toBe(listReadsBefore);
    expect(queryClient.getQueryCache().findAll({ queryKey: ["drivers", "list"] }).every((query) => !query.state.isInvalidated)).toBe(true);

    // The row shows the reply at once: inactive, without a vehicle, with its tooltip.
    const cells = within(screen.getByRole("table")).getAllByRole("cell");
    expect(cells[2]).toHaveTextContent(/^Bez vozila$/);
    const state = within(cells[3]).getByRole("button", { name: "Neaktivan" });
    expect(state).toHaveAccessibleDescription(deactivationTooltip);
    expect(cells[0].closest("tr")).toHaveClass("users-table__row--inactive");

    // Izmeni stays, blocked with its reason.
    const edit = within(cells[4]).getByRole("button", { name: "Izmeni podatke vozača Petrović Marko" });
    expect(edit).toHaveAttribute("aria-disabled", "true");
    expect(edit).toHaveAccessibleDescription(inactiveExplanation);
    // The same button now reads Ponovo aktiviraj and has focus.
    expect(within(cells[4]).getAllByRole("button").map((button) => button.textContent)).toEqual(["Izmeni", "Ponovo aktiviraj"]);
    expect(within(cells[4]).getByRole("button", { name: "Ponovo aktiviraj" })).toHaveFocus();

    // The pop-up appeared only once.
    expect(popUpTexts()).toEqual(["Vozač Petrović Marko je deaktiviran."]);
  });

  it("marks the vehicle list stale also when the row showed no vehicle", async () => {
    const { queryClient } = await start([{ status: 200, data: deactivated }], { driver: { ...row, currentVehicle: null } });
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(true);
  });

  it("shows DRIVER_ALREADY_INACTIVE in the dialog and keeps it open with the reason", async () => {
    await start([rejection(400, "DRIVER_ALREADY_INACTIVE", alreadyInactiveMessage)]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(alreadyInactiveMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(within(dialog).getByLabelText("Razlog deaktivacije")).toHaveValue("Otišao");
    expectNoPopUp();
  });

  it("treats a connectivity failure as an unknown outcome that marks both lists stale, then adds the remembered-outcome hint to DRIVER_ALREADY_INACTIVE", async () => {
    const { server, queryClient } = await start([
      "network-error",
      rejection(400, "DRIVER_ALREADY_INACTIVE", alreadyInactiveMessage),
    ]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(allStale(queryClient, ["drivers", "list"])).toBe(true);
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(true);
    expect(server.calls("post", "/drivers/1/deactivate")).toBe(1);

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyInactiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("post", "/drivers/1/deactivate")).toBe(2);
    expectNoPopUp();
  });

  it("shows a reason field error from the server beside the field, and other failures as the general message", async () => {
    await start([
      { status: 400, data: { title: "Validation", status: 400, errors: { reason: [reasonMessage] } } },
      { status: 500, data: "" },
    ]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    await confirm(dialog);
    expect(within(dialog).getByText(reasonMessage)).toHaveClass("field-error");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);
  });

  it("shows DRIVER_NOT_FOUND in the dialog and keeps it open", async () => {
    await start([rejection(404, "DRIVER_NOT_FOUND", "Vozač nije pronađen.")]);
    const dialog = await openDialog();
    await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao");

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozač nije pronađen.");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
  });

  describe("on a narrow screen", () => {
    it("opens from the button at the bottom of the card, updates the card in place, and leaves focus on its Ponovo aktiviraj", async () => {
      setScreen("narrow");
      await start([{ status: 200, data: deactivated }]);
      const card = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(within(card).getByText("Aktivan")).toHaveClass("status-pill--active");

      const dialog = await openDialog(card);
      await userEvent.type(within(dialog).getByLabelText("Razlog deaktivacije"), "Otišao iz firme.");
      await userEvent.click(within(dialog).getByRole("button", { name: "Deaktiviraj" }));

      await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
      const updated = document.querySelector<HTMLElement>(".card-list > .record-card")!;
      expect(updated).toHaveClass("driver-card--inactive");
      const state = within(updated.querySelector<HTMLElement>(".record-card__trailing")!).getByRole("button", { name: "Neaktivan" });
      expect(state).toHaveAccessibleDescription(deactivationTooltip);
      expect(within(updated).getByRole("button", { name: "Izmeni podatke vozača Petrović Marko" })).toHaveAttribute(
        "aria-disabled",
        "true",
      );
      expect(within(updated).queryByRole("button", { name: "Deaktiviraj" })).not.toBeInTheDocument();
      expect(within(updated).getByRole("button", { name: "Ponovo aktiviraj" })).toHaveFocus();
      expect(popUpTexts()).toEqual(["Vozač Petrović Marko je deaktiviran."]);
    });
  });
});
