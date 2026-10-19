import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  AxiosError,
  AxiosHeaders,
  type AxiosAdapter,
  type AxiosResponse,
  type InternalAxiosRequestConfig,
} from "axios";
import { afterEach, describe, expect, it, vi } from "vitest";
import { api } from "../api/api";
import type { CurrentSession } from "../api/authentication";
import { renderApp } from "../test/renderApp";
import { defaultLifetime } from "../test/sessionFixtures";
import { passwordChangeUncertainMessage } from "../utils/passwordChangeOutcome";

const normalSession: CurrentSession = {
  username: "administrator",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Administrator",
  requiresPasswordChange: false,
  ...defaultLifetime,
};

type ChangeOutcome =
  | { status: number; data?: unknown }
  | "network-error"
  | { pending: Promise<void> };

function respond(
  config: InternalAxiosRequestConfig,
  status: number,
  data: unknown,
): Promise<AxiosResponse> {
  const response: AxiosResponse = {
    data,
    status,
    statusText: "",
    headers: new AxiosHeaders(),
    config,
  };
  if (status >= 200 && status < 300) {
    return Promise.resolve(response);
  }
  return Promise.reject(
    new AxiosError(
      `Request failed with status code ${status}`,
      AxiosError.ERR_BAD_REQUEST,
      config,
      undefined,
      response,
    ),
  );
}

// Replaces only the HTTP transport, so the real API helpers, auth context, routes and
// page all run.
function serve(outcome: ChangeOutcome, session: CurrentSession = normalSession): AxiosAdapter {
  return vi.fn<AxiosAdapter>(async (config) => {
    if (config.url === "/auth/session") {
      return respond(config, 200, session);
    }
    if (config.url === "/application/access") {
      return respond(config, 204, "");
    }
    if (config.url === "/auth/antiforgery") {
      return respond(config, 200, { requestToken: "change-token" });
    }
    if (config.url === "/auth/session/activity" && config.method === "post") {
      // Typing and clicking are genuine activity and renew the session.
      return respond(config, 200, defaultLifetime);
    }
    if (config.url === "/auth/password-change" && config.method === "post") {
      if (outcome === "network-error") {
        throw new AxiosError("Network Error", AxiosError.ERR_NETWORK, config);
      }
      if ("pending" in outcome) {
        await outcome.pending;
        return respond(config, 204, "");
      }
      return respond(config, outcome.status, outcome.data ?? "");
    }
    throw new Error(`Unexpected request: ${config.method} ${config.url}`);
  });
}

function rejection(code: string, message: string): ChangeOutcome {
  return { status: 400, data: { code, message } };
}

async function fillForm(currentPassword: string, newPassword: string, confirmation: string) {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText("Trenutna lozinka"), currentPassword);
  await user.type(screen.getByLabelText("Nova lozinka"), newPassword);
  await user.type(screen.getByLabelText("Potvrda nove lozinke"), confirmation);
  await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
}

function changeRequests(adapter: AxiosAdapter) {
  return vi.mocked(adapter).mock.calls.filter(([config]) => config.url === "/auth/password-change");
}

describe("voluntary password change", () => {
  const originalAdapter = api.defaults.adapter;

  afterEach(() => {
    api.defaults.adapter = originalAdapter;
    vi.restoreAllMocks();
  });

  it("asks for the current password, the new password and its confirmation without an alert", async () => {
    api.defaults.adapter = serve({ status: 204 });

    renderApp("/lozinka");

    expect(await screen.findByLabelText("Trenutna lozinka")).toHaveAttribute(
      "autocomplete",
      "current-password",
    );
    expect(screen.getByLabelText("Nova lozinka")).toHaveAttribute("autocomplete", "new-password");
    expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveAttribute(
      "autocomplete",
      "new-password",
    );
    expect(screen.getByRole("link", { name: "Nazad" })).toHaveAttribute("href", "/");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("requires every field and checks confirmation and policy without submitting", async () => {
    const adapter = serve({ status: 204 });
    api.defaults.adapter = adapter;
    renderApp("/lozinka");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Promeni lozinku" }));

    expect(await screen.findByText("Trenutna lozinka je obavezna.")).toBeInTheDocument();
    expect(screen.getByText("Nova lozinka je obavezna.")).toBeInTheDocument();
    expect(screen.getByText("Potvrda nove lozinke je obavezna.")).toBeInTheDocument();

    await fillForm("Trenutna1!", "slaba", "druga");

    expect(await screen.findAllByText(/Lozinka mora imati najmanje 8 karaktera/)).toHaveLength(2);
    expect(screen.getByText("Nova lozinka i potvrda lozinke se ne podudaraju.")).toBeInTheDocument();
    expect(changeRequests(adapter)).toHaveLength(0);
  });

  it("clears the session and private data and asks for a new sign-in after success", async () => {
    const adapter = serve({ status: 204 });
    api.defaults.adapter = adapter;
    const { queryClient } = renderApp("/lozinka");
    queryClient.setQueryData(["private-data"], "tajna");

    await fillForm("Trenutna1!", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Lozinka je uspešno promenjena. Prijavite se novom lozinkom.",
    );
    expect(queryClient.getQueryData(["private-data"])).toBeUndefined();
    const [[request]] = changeRequests(adapter);
    expect(request.headers["X-CSRF-TOKEN"]).toBe("change-token");
    expect(JSON.parse(request.data as string)).toEqual({
      currentPassword: "Trenutna1!",
      newPassword: "NovaLozinka7#",
      confirmNewPassword: "NovaLozinka7#",
    });
  });

  it("treats 401 as an ended session and explains that the password was not changed", async () => {
    api.defaults.adapter = serve({ status: 401 });
    const { queryClient } = renderApp("/lozinka");
    queryClient.setQueryData(["private-data"], "tajna");

    await fillForm("Trenutna1!", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Sesija više nije važeća. Lozinka nije promenjena. Prijavite se ponovo.",
    );
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(queryClient.getQueryData(["private-data"])).toBeUndefined();
  });

  it("shows an incorrect current password at the current-password field", async () => {
    api.defaults.adapter = serve(
      rejection("CURRENT_PASSWORD_INCORRECT", "Trenutna lozinka nije ispravna."),
    );
    renderApp("/lozinka");

    await fillForm("Pogresna9?", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByText("Trenutna lozinka nije ispravna.")).toBeInTheDocument();
    expect(screen.getByLabelText("Trenutna lozinka")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Nova lozinka")).toHaveAttribute("aria-invalid", "false");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Promena lozinke" })).toBeInTheDocument();
  });

  it("shows an unchanged password at the new-password field", async () => {
    api.defaults.adapter = serve(
      rejection("PASSWORD_UNCHANGED", "Nova lozinka mora biti različita od trenutne lozinke."),
    );
    renderApp("/lozinka");

    await fillForm("Trenutna1!", "Trenutna1!", "Trenutna1!");

    expect(
      await screen.findByText("Nova lozinka mora biti različita od trenutne lozinke."),
    ).toBeInTheDocument();
    expect(screen.getByLabelText("Nova lozinka")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Trenutna lozinka")).toHaveAttribute("aria-invalid", "false");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Promena lozinke" })).toBeInTheDocument();
  });

  it("shows a locked change as a form alert without signing out", async () => {
    const lockedMessage =
      "Previše neuspešnih pokušaja. Promena lozinke i prijava su privremeno onemogućene. Pokušajte ponovo za 15 minuta.";
    const adapter = serve(rejection("PASSWORD_CHANGE_LOCKED", lockedMessage));
    api.defaults.adapter = adapter;
    renderApp("/lozinka");

    await fillForm("Trenutna1!", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("alert")).toHaveTextContent(lockedMessage);
    expect(screen.getByRole("heading", { name: "Promena lozinke" })).toBeInTheDocument();
    expect(adapter).not.toHaveBeenCalledWith(expect.objectContaining({ url: "/auth/sign-out" }));
  });

  it("keeps the input and reports an unknown outcome on a network error", async () => {
    const adapter = serve("network-error");
    api.defaults.adapter = adapter;
    renderApp("/lozinka");

    await fillForm("Trenutna1!", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("alert")).toHaveTextContent(passwordChangeUncertainMessage);
    expect(changeRequests(adapter)).toHaveLength(1);
    expect(screen.getByLabelText("Trenutna lozinka")).toHaveValue("Trenutna1!");
    expect(screen.getByLabelText("Nova lozinka")).toHaveValue("NovaLozinka7#");
    expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveValue("NovaLozinka7#");
  });

  it("disables the submit button while the change is in progress", async () => {
    let finish: () => void = () => {};
    const pending = new Promise<void>((resolve) => {
      finish = resolve;
    });
    api.defaults.adapter = serve({ pending });
    renderApp("/lozinka");

    await fillForm("Trenutna1!", "NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("button", { name: "Promena lozinke..." })).toBeDisabled();
    finish();
    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
  });

  it("redirects a restricted session to the mandatory change", async () => {
    api.defaults.adapter = serve({ status: 204 }, { ...normalSession, requiresPasswordChange: true });

    renderApp("/lozinka");

    expect(
      await screen.findByRole("heading", { name: "Promena lozinke je obavezna" }),
    ).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByLabelText("Trenutna lozinka")).not.toBeInTheDocument());
  });
});
