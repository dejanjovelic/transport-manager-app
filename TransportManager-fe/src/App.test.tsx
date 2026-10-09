import { act, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { CurrentSession } from "./api/authentication";
import {
  getCurrentSession,
  replaceTemporaryPassword,
  signIn,
  verifyNormalAccess,
} from "./api/authentication";
import { renderApp } from "./test/renderApp";

vi.mock("./api/authentication", async (importOriginal) => {
  const actual = await importOriginal<typeof import("./api/authentication")>();
  return {
    ...actual,
    getCurrentSession: vi.fn(),
    replaceTemporaryPassword: vi.fn(),
    signIn: vi.fn(),
    verifyNormalAccess: vi.fn(),
  };
});

const normalSession: CurrentSession = {
  username: "administrator",
  firstName: "Petar",
  lastName: "Petrović",
  role: "Administrator",
  requiresPasswordChange: false,
};

const unauthorizedError = {
  isAxiosError: true,
  response: { status: 401 },
};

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
    vi.mocked(getCurrentSession).mockResolvedValue({
      ...normalSession,
      requiresPasswordChange: true,
    });

    renderApp("/");

    expect(
      await screen.findByRole("heading", { name: "Promena lozinke je obavezna" }),
    ).toBeInTheDocument();
    expect(screen.queryByText(/Dobro došli/)).not.toBeInTheDocument();
  });

  it("allows a normal session into the private application shell", async () => {
    vi.mocked(getCurrentSession).mockResolvedValue(normalSession);

    renderApp("/");

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByText("Administrator")).not.toBeInTheDocument();
    expect(verifyNormalAccess).toHaveBeenCalledOnce();
  });
});

describe("mandatory password change", () => {
  const restrictedSession: CurrentSession = {
    ...normalSession,
    requiresPasswordChange: true,
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCurrentSession).mockResolvedValue(restrictedSession);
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

  it("keeps the form and reports that nothing changed when the server is unreachable", async () => {
    vi.mocked(replaceTemporaryPassword).mockRejectedValue(new Error("Network Error"));
    renderApp("/promena-lozinke");

    await fillForm("NovaLozinka7#", "NovaLozinka7#");

    expect(await screen.findByRole("alert")).toHaveTextContent("Lozinka nije promenjena.");
    expect(screen.getByLabelText("Potvrda nove lozinke")).toHaveValue("NovaLozinka7#");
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

describe("login page", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCurrentSession).mockRejectedValue(unauthorizedError);
  });

  it("shows permanent lockout guidance and no excluded account options", async () => {
    renderApp("/login");

    expect(await screen.findByText(/Nakon 5 neuspešnih pokušaja/)).toHaveTextContent(
      "Nakon 5 neuspešnih pokušaja nalog se privremeno zaključava na 15 minuta. Ako ne možete da se prijavite, sačekajte 15 minuta i pokušajte ponovo.",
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
  });

  it("ignores a stale bootstrap 401 after a successful sign-in", async () => {
    const user = userEvent.setup();
    let rejectBootstrap: ((reason: unknown) => void) | undefined;
    vi.mocked(getCurrentSession).mockImplementation(
      () => new Promise((_resolve, reject) => {
        rejectBootstrap = reject;
      }),
    );
    vi.mocked(signIn).mockResolvedValue(normalSession);
    renderApp("/login");

    expect(getCurrentSession).toHaveBeenCalledOnce();
    expect(rejectBootstrap).toBeTypeOf("function");
    await user.type(screen.getByLabelText("Korisničko ime"), "administrator");
    await user.type(screen.getByLabelText("Lozinka"), "Privremena1!");
    await user.click(screen.getByRole("button", { name: "Prijavi se" }));

    expect(await screen.findByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(verifyNormalAccess).toHaveBeenCalledOnce();

    await act(async () => {
      rejectBootstrap?.(unauthorizedError);
      await Promise.resolve();
    });

    expect(screen.getByText("Dobro došli, Petar.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Prijava" })).not.toBeInTheDocument();
  });
});
