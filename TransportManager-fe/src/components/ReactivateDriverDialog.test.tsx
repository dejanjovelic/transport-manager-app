import { screen, waitFor, within } from "@testing-library/react";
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

const alreadyActiveMessage = "Vozač je već aktivan.";
const unknownOutcomeMessage =
  "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.";
const rememberedOutcomeHint = "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozača u listi.";
const genericFailureMessage = "Vozač nije ponovo aktiviran. Pokušajte ponovo.";
const inactiveExplanation = "Neaktivan vozač se ne može menjati.";
const successPopUp = "Vozač Petrović Marko je ponovo aktiviran.";

const dialogTitle = "Ponovna aktivacija vozača";
const editName = "Izmeni podatke vozača Petrović Marko";

const inactive: Driver = {
  id: 1,
  firstName: "Marko",
  lastName: "Petrović",
  phoneNumber: "064 123 4567",
  note: null,
  currentVehicle: null,
  isActive: false,
  deactivation: { reason: "Otišao iz firme.", deactivatedAt: "2026-11-15T12:00:00Z", deactivatedByName: "Petar Jović" },
  version: 5,
};

// The reply of a successful reactivation: active, without a vehicle or a deactivation.
const reactivated: Driver = { ...inactive, isActive: true, deactivation: null, version: 6 };

// A second inactive driver above the first, so a wrong row's update or focus shows.
const other: Driver = { ...inactive, id: 2, firstName: "Jovan", lastName: "Bojić", version: 3 };

function list(items: Driver[]): DriverList {
  return { items, page: 1, pageSize: 25, totalCount: items.length, totalPages: 1 };
}

const rejection = (status: number, code: string, message: string): Reply => ({ status, data: { code, message } });

type QueryClient = ReturnType<typeof renderApp>["queryClient"];

/** Answers each reactivation with the next reply in order (the last one repeats). */
async function start(saveReplies: (Reply | Promise<Reply>)[]) {
  const server = createSessionServer();
  server.on("get /auth/session", (config) =>
    reply(config, { status: 200, data: { ...testUser, role: "Administrator", requiresPasswordChange: false, ...defaultLifetime } }),
  );
  server.on("get /drivers", (config) => reply(config, { status: 200, data: list([other, inactive]) }));
  const replies = [...saveReplies];
  const bodies: unknown[] = [];
  server.on("post /drivers/1/reactivate", async (config: InternalAxiosRequestConfig): Promise<AxiosResponse> => {
    bodies.push(config.data);
    const next = replies.length > 1 ? replies.shift()! : replies[0];
    return reply(config, await next);
  });
  api.defaults.adapter = server.adapter;
  const rendered = renderApp("/vozaci");
  // The first render of a test file can be slow; this waits for the loaded list, not a fixed time.
  await screen.findByRole("button", { name: editName }, { timeout: 10_000 });
  // A vehicle list page and a driver picker as the vehicle page would have cached them, to see
  // which of them a write marks stale.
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

/** The table row (or card) of Petrović Marko. */
function record(selector: "tr" | ".record-card" = "tr") {
  return screen.getByRole("button", { name: editName }).closest<HTMLElement>(selector)!;
}

function moreButton(container: HTMLElement = record()) {
  return within(container).getByRole("button", { name: "Još" });
}

async function openDialog(container: HTMLElement = record()) {
  await userEvent.click(moreButton(container));
  await userEvent.click(screen.getByRole("menuitem", { name: "Ponovo aktiviraj" }));
  return screen.getByRole("dialog", { name: dialogTitle });
}

async function confirm(dialog: HTMLElement) {
  await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));
  await waitFor(() => expect(within(dialog).getByRole("button", { name: "Aktiviraj" })).toBeEnabled());
}

// Each test drives the whole app through a dialog; on a slow machine that takes several seconds.
describe("reactivate driver dialog", { timeout: 20_000 }, () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
  });

  it("opens as a centred dialog from the only Još item of an inactive row, with the confirmation text", async () => {
    const { bodies } = await start([{ status: 200, data: reactivated }]);

    await userEvent.click(moreButton());
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.textContent)).toEqual(["Ponovo aktiviraj"]);
    expect(items[0]).not.toHaveAttribute("aria-disabled");
    expect(items[0].querySelector("svg.lucide-user-check")).toHaveAttribute("aria-hidden", "true");
    await userEvent.click(items[0]);
    const dialog = screen.getByRole("dialog", { name: dialogTitle });

    expect(dialog).not.toHaveClass("dialog--panel");
    expect(dialog.querySelector(".dialog__icon svg.lucide-user-check")).not.toBeNull();
    expect(within(dialog).getByText(/biće ponovo aktiviran/)).toHaveTextContent(
      /^Vozač Petrović Marko biće ponovo aktiviran, bez vozila\.$/,
    );
    expect(within(dialog).getAllByRole("button")).toHaveLength(2);
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Aktiviraj" })).not.toHaveClass("danger");
    // Nothing is sent before the confirmation.
    expect(bodies).toEqual([]);
  });

  it("closes on Otkaži with focus back on the row's Još, and sends nothing", async () => {
    const { bodies } = await start([{ status: 200, data: reactivated }]);
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Otkaži" }));

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(moreButton()).toHaveFocus();
    expect(within(record()).getByRole("button", { name: "Neaktivan" })).toBeInTheDocument();
    expect(bodies).toEqual([]);
    expectNoPopUp();
  });

  it("cannot be closed or confirmed again while the request is in flight, and closes on Escape otherwise", async () => {
    let release: (value: Reply) => void = () => undefined;
    const pending = new Promise<Reply>((resolve) => {
      release = resolve;
    });
    const { bodies } = await start([pending]);
    await openDialog();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(bodies).toEqual([]);

    const dialog = await openDialog();
    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    const waiting = within(dialog).getByRole("button", { name: "Aktivacija…" });
    expect(waiting).toBeDisabled();
    expect(within(dialog).getByRole("button", { name: "Otkaži" })).toBeDisabled();
    await userEvent.click(waiting);
    await userEvent.keyboard("{Escape}");
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    await waitFor(() => expect(bodies).toHaveLength(1));
    expectNoPopUp();

    release({ status: 200, data: reactivated });

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(bodies).toHaveLength(1);
    expect(popUpTexts()).toEqual([successPopUp]);
  });

  it("sends no body with the anti-forgery header, closes with focus on the row's Još, shows the row active in place, and shows the pop-up once", async () => {
    const { server, bodies, queryClient } = await start([{ status: 200, data: reactivated }]);
    const listReadsBefore = server.calls("get", "/drivers");
    const dialog = await openDialog();

    await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(moreButton()).toHaveFocus();
    expect(bodies).toEqual([undefined]);
    const post = server.adapter.mock.calls.find(
      ([config]) => config.method === "post" && config.url === "/drivers/1/reactivate",
    );
    expect(post?.[0].headers["X-CSRF-TOKEN"]).toBe("token");
    expect(popUpTexts()).toEqual([successPopUp]);
    // The row is updated from the reply, without a new read; the driver can be chosen again, so the
    // pickers are stale, and no vehicle changed.
    expect(server.calls("get", "/drivers")).toBe(listReadsBefore);
    expect(allStale(queryClient, ["drivers", "assignable"])).toBe(true);
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(false);

    const cells = within(record()).getAllByRole("cell");
    expect(cells[2]).toHaveTextContent(/^Bez vozila$/);
    expect(within(cells[3]).getByText("Aktivan")).toHaveClass("status-pill--active");
    expect(within(cells[3]).queryByRole("button")).not.toBeInTheDocument();
    expect(record()).not.toHaveClass("users-table__row--inactive");
    const edit = within(cells[4]).getByRole("button", { name: editName });
    expect(edit).not.toHaveAttribute("aria-disabled");
    expect(edit).not.toHaveAccessibleDescription(inactiveExplanation);
    // The other row is untouched.
    expect(screen.getByRole("button", { name: "Izmeni podatke vozača Bojić Jovan" })).toHaveAttribute("aria-disabled", "true");

    await userEvent.click(moreButton());
    const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
    expect(items.map((item) => item.textContent)).toEqual(["Deaktiviraj"]);

    // The pop-up appeared only once.
    expect(popUpTexts()).toEqual([successPopUp]);
  });

  it("shows DRIVER_ALREADY_ACTIVE in the dialog and keeps it open", async () => {
    await start([rejection(400, "DRIVER_ALREADY_ACTIVE", alreadyActiveMessage)]);
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(alreadyActiveMessage);
    expect(within(dialog).getByRole("alert")).not.toHaveTextContent(rememberedOutcomeHint);
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expectNoPopUp();
  });

  it("treats a connectivity failure as an unknown outcome that marks the driver queries stale, then adds the remembered-outcome hint to DRIVER_ALREADY_ACTIVE", async () => {
    const { server, queryClient } = await start([
      "network-error",
      rejection(400, "DRIVER_ALREADY_ACTIVE", alreadyActiveMessage),
    ]);
    const dialog = await openDialog();

    await confirm(dialog);

    expect(within(dialog).getByRole("alert")).toHaveTextContent(unknownOutcomeMessage);
    expect(allStale(queryClient, ["drivers", "list"])).toBe(true);
    expect(allStale(queryClient, ["drivers", "assignable"])).toBe(true);
    expect(allStale(queryClient, ["vehicles", "list"])).toBe(false);
    expect(server.calls("post", "/drivers/1/reactivate")).toBe(1);

    await confirm(dialog);

    const alert = within(dialog).getByRole("alert");
    expect(alert).toHaveTextContent(alreadyActiveMessage);
    expect(alert).toHaveTextContent(rememberedOutcomeHint);
    expect(server.calls("post", "/drivers/1/reactivate")).toBe(2);
    expectNoPopUp();
  });

  it("shows DRIVER_NOT_FOUND in the dialog, and an unexpected failure as the general message", async () => {
    await start([rejection(404, "DRIVER_NOT_FOUND", "Vozač nije pronađen."), { status: 500, data: "" }]);
    const dialog = await openDialog();

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vozač nije pronađen.");

    await confirm(dialog);
    expect(within(dialog).getByRole("alert")).toHaveTextContent(genericFailureMessage);
    expect(screen.getByRole("dialog", { name: dialogTitle })).toBeInTheDocument();
    expectNoPopUp();
  });

  describe("on a narrow screen", () => {
    it("opens from the Još menu at the bottom of the card, updates the card in place, and returns focus to its Još", async () => {
      setScreen("narrow");
      await start([{ status: 200, data: reactivated }]);
      expect(record(".record-card")).toHaveClass("driver-card--inactive");

      const dialog = await openDialog(record(".record-card"));
      await userEvent.click(within(dialog).getByRole("button", { name: "Aktiviraj" }));

      await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
      const updated = record(".record-card");
      expect(moreButton(updated)).toHaveFocus();
      expect(updated).not.toHaveClass("driver-card--inactive");
      expect(within(updated.querySelector<HTMLElement>(".record-card__trailing")!).getByText("Aktivan")).toHaveClass(
        "status-pill--active",
      );
      expect(within(updated).getByText("Bez vozila")).toBeInTheDocument();
      expect(within(updated).getByRole("button", { name: editName })).not.toHaveAttribute("aria-disabled");
      await userEvent.click(moreButton(updated));
      const items = within(screen.getByRole("menu", { name: "Još" })).getAllByRole("menuitem");
      expect(items.map((item) => item.textContent)).toEqual(["Deaktiviraj"]);
      expect(popUpTexts()).toEqual([successPopUp]);
    });
  });
});
