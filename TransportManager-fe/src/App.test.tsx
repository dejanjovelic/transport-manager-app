import { act, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { QueryClient } from "@tanstack/react-query";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CurrentSession } from "./api/authentication";
import {
  getCurrentSession,
  replaceTemporaryPassword,
  signIn,
  signOut,
  verifyNormalAccess,
} from "./api/authentication";
import { renderApp } from "./test/renderApp";
import { passwordChangeUncertainMessage } from "./utils/passwordChangeOutcome";
import { defaultLifetime, withDeadlines } from "./test/sessionFixtures";

vi.mock("./api/authentication", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./api/authentication")>();
  return {
    ...actual,
    getCurrentSession: vi.fn(),
    replaceTemporaryPassword: vi.fn(),
    signIn: vi.fn(),
    signOut: vi.fn(),
    verifyNormalAccess: vi.fn(),
    // Clicks and typing are genuine activity and renew the session.
    renewSessionActivity: vi.fn(async () =>
      (await import("./test/sessionFixtures")).freshDeadlines()),
  };
});

const normalSession: CurrentSession = {
  username: "administrator",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Administrator",
  requiresPasswordChange: false,
  ...defaultLifetime,
};

const unauthorizedError = {
  isAxiosError: true,
  response: { status: 401 },
};

// The private query starts after the page commits, so the call can follow the first
// paint by a tick; it must still happen exactly once.
async function expectAccessCheckedOnce() {
  await waitFor(() => expect(verifyNormalAccess).toHaveBeenCalledOnce());
  await act(async () => {
    await Promise.resolve();
  });
  expect(verifyNormalAccess).toHaveBeenCalledOnce();
}

describe("authentication routes", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(verifyNormalAccess).mockResolvedValue();
  });

  it("redirects an unauthenticated private route to login", async () => {
    vi.mocked(getCurrentSession).mockRejectedValue(unauthorizedError);

    renderApp("/");

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
  });

  it("routes a restricted session away from normal private content", async () => {
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines({
      ...normalSession,
      requiresPasswordChange: true,
    }));

    renderApp("/");

    expect(
      await screen.findByRole("heading", { name: "Promena lozinke je obavezna" }),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Dobro došli/)).not.toBeInTheDocument();
  });

  it("allows a normal session into the private application shell", async () => {
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines(normalSession));

    renderApp("/");

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    // The role is shown only as the label in the side menu's user box.
    expect(screen.getByText("Administrator")).toHaveClass("user-box__role");
    await expectAccessCheckedOnce();
  });
});

describe("mandatory password change", () => {
  const restrictedSession: CurrentSession = {
    ...normalSession,
    requiresPasswordChange: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines(restrictedSession));
  });

  async function fillForm(newPassword: string, confirmation: string) {
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("Nova lozinka"), newPassword);
    await user.type(screen.getByLabelText("Potvrda nove lozinke"), confirmation);
    await user.click(screen.getByRole("button", { name: "Promeni lozinku" }));
  }

  it("asks only for the new password and its confirmation", async () => {
    const { container } = renderApp("/promena-lozinke");

    expect(await screen.findByLabelText("Nova lozinka")).toBeInTheDocument();
    expect(screen.getByLabelText("Potvrda nove lozinke")).toBeInTheDocument();
    expect(container.querySelectorAll("input")).toHaveLength(2);
    expect(screen.queryByLabelText(/privremen|trenutn/i)).not.toBeInTheDocument();
  });

  it("rejects a mismatched confirmation without submitting", async () => {
    renderApp("/promena-lozinke");

    await fillForm("NovaLozinka7#", "DrugaLozinka7#");

    expect(
      await screen.findByText("Nova lozinka i potvrda lozinke se ne podudaraju."),
    ).toBeInTheDocument();
    expect(replaceTemporaryPassword).not.toHaveBeenCalled();
  });

  it("rejects a password that does not satisfy the policy without submitting", async () => {
    renderApp("/promena-lozinke");

    await fillForm("slaba", "slaba");

    expect(await screen.findAllByText(/Lozinka mora imati najmanje 8 karaktera/)).toHaveLength(2);
    expect(screen.getByLabelText("Nova lozinka")).toHaveAttribute("aria-invalid", "true");
    expect(replaceTemporaryPassword).not.toHaveBeenCalled();
  });

  it("shows the server rejection and keeps the entered values", async () => {
    vi.mocked(replaceTemporaryPassword).mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 400,
        data: {
          code: "PASSWORD_REUSED",
          message: "Nova lozinka mora biti različita od privremene lozinke.",
        },
      },
    });
    renderApp("/promena-lozinke");

    await fillForm("Privremena1!", "Privremena1!");

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Nova lozinka mora biti različita od privremene lozinke.",
    );
    expect(screen.getByLabelText("Nova lozinka")).toHaveValue("Privremena1!");
    expect(
      screen.getByRole("heading", { name: "Promena lozinke je obavezna" }),
    ).toBeInTheDocument();
  });

  it("keeps the form and reports an unknown outcome when the server is unreachable", async () => {
    vi.mocked(replaceTemporaryPassword).mockRejectedValue(new Error("Network Error"));
    renderApp("/promena-lozinke");

    await fillForm("NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("alert")).toHaveTextContent(passwordChangeUncertainMessage);
    expect(screen.getByLabelText("Nova lozinka")).toHaveValue("NovaLozinka7#");
    expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveValue("NovaLozinka7#");
    expect(replaceTemporaryPassword).toHaveBeenCalledOnce();
  });

  it("requires a new sign-in after a successful change", async () => {
    vi.mocked(replaceTemporaryPassword).mockResolvedValue();
    renderApp("/promena-lozinke");

    await fillForm("NovaLozinka7#", "NovaLozinka7#");

    expect(replaceTemporaryPassword).toHaveBeenCalledWith({
      newPassword: "NovaLozinka7#",
      confirmNewPassword: "NovaLozinka7#",
    });
    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.getByRole("status")).toHaveTextContent(
      "Lozinka je uspešno promenjena. Prijavite se novom lozinkom.",
    );
    expect(verifyNormalAccess).not.toHaveBeenCalled();
  });
});

describe("sign-out", () => {
  const otherUser: CurrentSession = {
    username: "operater",
    firstName: "Marko",
    lastName: "Marković",
    role: "Operator",
    requiresPasswordChange: false,
    ...defaultLifetime,
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines(normalSession));
    vi.mocked(verifyNormalAccess).mockResolvedValue();
  });

  const privateRecordsKey = ["private-records"];
  const privateRecords = [{ id: 1, note: "Privatni podatak korisnika Petar" }];

  function seedPrivateData(queryClient: QueryClient) {
    act(() => {
      queryClient.setQueryData(privateRecordsKey, privateRecords);
    });
    expect(queryClient.getQueryData(privateRecordsKey)).toEqual(privateRecords);
  }

  async function signInAs(username: string) {
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("Korisničko ime"), username);
    await user.type(screen.getByLabelText("Lozinka"), "Lozinka7#");
    await user.click(screen.getByRole("button", { name: "Prijavi se" }));
  }

  it("clears private query data and shows login after the server confirms sign-out", async () => {
    const user = userEvent.setup();
    vi.mocked(signOut).mockResolvedValue();
    const { queryClient } = renderApp("/");
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    seedPrivateData(queryClient);

    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.queryByText(/Dobro došli/)).not.toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(signOut).toHaveBeenCalledOnce();
  });

  it("does not restore the previous user's data after another user signs in", async () => {
    const user = userEvent.setup();
    vi.mocked(signOut).mockResolvedValue();
    vi.mocked(signIn).mockResolvedValue(withDeadlines(otherUser));
    const { queryClient } = renderApp("/");
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    seedPrivateData(queryClient);
    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    await signInAs("operater");

    expect(await screen.findByText("Dobro došli, Marko.")).toBeInTheDocument();
    expect(screen.queryByText(/Petar/)).not.toBeInTheDocument();
    expect(queryClient.getQueryData(privateRecordsKey)).toBeUndefined();
    // The private query runs again for the new user rather than being served from cache.
    await waitFor(() => expect(verifyNormalAccess).toHaveBeenCalledTimes(2));
    await act(async () => {
      await Promise.resolve();
    });
    expect(verifyNormalAccess).toHaveBeenCalledTimes(2);
  });

  it("discards an unsaved restricted-session draft so the next user cannot see it", async () => {
    const user = userEvent.setup();
    vi.mocked(getCurrentSession).mockResolvedValue(withDeadlines({
      ...normalSession,
      requiresPasswordChange: true,
    }));
    vi.mocked(signOut).mockResolvedValue();
    vi.mocked(signIn).mockResolvedValue(withDeadlines({ ...otherUser, requiresPasswordChange: true }));
    renderApp("/promena-lozinke");
    await user.type(await screen.findByLabelText("Nova lozinka"), "NacrtLozinke1!");
    await user.type(screen.getByLabelText("Potvrda nove lozinke"), "NacrtLozinke1!");

    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.queryByDisplayValue("NacrtLozinke1!")).not.toBeInTheDocument();
    expect(replaceTemporaryPassword).not.toHaveBeenCalled();

    await signInAs("operater");

    expect(
      await screen.findByRole("heading", { name: "Promena lozinke je obavezna" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Marko Marković")).toBeInTheDocument();
    expect(screen.queryByText(/Petar/)).not.toBeInTheDocument();
    expect(screen.getByLabelText("Nova lozinka")).toHaveValue("");
    expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveValue("");
  });

  it("treats 401 as already signed out without showing an error", async () => {
    const user = userEvent.setup();
    vi.mocked(signOut).mockRejectedValue(unauthorizedError);
    const { queryClient } = renderApp("/");
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.queryByText(/Odjava nije uspela/)).not.toBeInTheDocument();
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0);
  });

  it("keeps the private page and its data while sign-out is pending and sends only one request", async () => {
    const user = userEvent.setup();
    let completeSignOut: (() => void) | undefined;
    vi.mocked(signOut).mockImplementation(
      () => new Promise<void>((resolve) => {
        completeSignOut = resolve;
      }),
    );
    const { queryClient } = renderApp("/");
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    seedPrivateData(queryClient);

    await user.dblClick(screen.getByRole("button", { name: "Odjavi se" }));

    const pendingButton = screen.getByRole("button", { name: "Odjavljivanje..." });
    expect(pendingButton).toBeDisabled();
    await user.click(pendingButton);
    expect(signOut).toHaveBeenCalledOnce();
    expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();
    expect(queryClient.getQueryData(privateRecordsKey)).toEqual(privateRecords);

    await act(async () => {
      completeSignOut?.();
      await Promise.resolve();
    });

    expect(await screen.findByRole("heading", { name: "Prijava" })).toBeInTheDocument();
    expect(signOut).toHaveBeenCalledOnce();
  });

  it.each([
    ["a server error", { isAxiosError: true, response: { status: 500 } }],
    ["a network error", new Error("Network Error")],
  ])("keeps the session, data and page and reports failure on %s", async (_name, failure) => {
    const user = userEvent.setup();
    vi.mocked(signOut).mockRejectedValue(failure);
    const { queryClient } = renderApp("/");
    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    seedPrivateData(queryClient);

    await user.click(screen.getByRole("button", { name: "Odjavi se" }));

    expect(
      await screen.findByText("Odjava nije uspela. Proverite vezu sa serverom i pokušajte ponovo."),
    ).toHaveAttribute("role", "alert");
    expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();
    expect(queryClient.getQueryData(privateRecordsKey)).toEqual(privateRecords);
    expect(screen.getByRole("button", { name: "Odjavi se" })).toBeEnabled();
  });
});

describe("login page", () => {
  const lockoutGuidance =
    "Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta. Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo ili se obratite administratoru.";

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCurrentSession).mockRejectedValue(unauthorizedError);
  });

  it("shows permanent lockout guidance and no excluded account options", async () => {
    renderApp("/login");

    expect(await screen.findByText(/Nakon 5 neuspešnih pokušaja/)).toHaveTextContent(
      lockoutGuidance,
    );
    expect(screen.queryByText(/Remember me/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/registr/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/zaborav/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/email/i)).not.toBeInTheDocument();
  });

  it("submits username and password and shows the generic failure", async () => {
    const user = userEvent.setup();
    vi.mocked(signIn).mockRejectedValue(unauthorizedError);
    renderApp("/login");

    await user.type(await screen.findByLabelText("Korisničko ime"), "administrator");
    await user.type(screen.getByLabelText("Lozinka"), "Pogresna1!");
    await user.click(screen.getByRole("button", { name: "Prijavi se" }));

    expect(signIn).toHaveBeenCalledWith({
      username: "administrator",
      password: "Pogresna1!",
    });
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Prijava nije uspela. Proverite korisničko ime i lozinku.",
    );
    expect(screen.getByText(/Nakon 5 neuspešnih pokušaja/)).toHaveTextContent(lockoutGuidance);
  });

  it("ignores a stale bootstrap 401 after a successful sign-in", async () => {
    const user = userEvent.setup();
    let rejectBootstrap: ((reason: unknown) => void) | undefined;
    vi.mocked(getCurrentSession).mockImplementation(
      () => new Promise((_resolve, reject) => {
        rejectBootstrap = reject;
      }),
    );
    vi.mocked(signIn).mockResolvedValue(withDeadlines(normalSession));
    renderApp("/login");

    expect(getCurrentSession).toHaveBeenCalledOnce();
    expect(rejectBootstrap).toBeTypeOf("function");
    await user.type(screen.getByLabelText("Korisničko ime"), "administrator");
    await user.type(screen.getByLabelText("Lozinka"), "Privremena1!");
    await user.click(screen.getByRole("button", { name: "Prijavi se" }));

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    await expectAccessCheckedOnce();

    await act(async () => {
      rejectBootstrap?.(unauthorizedError);
      await Promise.resolve();
    });

    expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();
  });
});
