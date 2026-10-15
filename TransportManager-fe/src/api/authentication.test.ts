import { beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "./api";
import { changePassword, replaceTemporaryPassword, signIn, signOut } from "./authentication";

vi.mock("./api", () => ({
  api: {
    get: vi.fn(),
    post: vi.fn(),
  },
}));

describe("authentication API", () => {
  beforeEach(() => vi.clearAllMocks());

  it("bootstraps anti-forgery and sends the request token with sign-in", async () => {
    vi.mocked(api.get).mockResolvedValueOnce({
      data: { requestToken: "request-token" },
    });
    vi.mocked(api.post).mockResolvedValueOnce({
      data: {
        username: "administrator",
        firstName: "Petar",
        lastName: "Petrović",
        role: "Administrator",
        requiresPasswordChange: false,
      },
    });

    await signIn({ username: "administrator", password: "Privremena1!" });

    expect(api.get).toHaveBeenCalledWith("/auth/antiforgery");
    expect(api.post).toHaveBeenCalledWith(
      "/auth/sign-in",
      { username: "administrator", password: "Privremena1!" },
      { headers: { "X-CSRF-TOKEN": "request-token" } },
    );
  });

  it("sends only the new password and confirmation with a fresh anti-forgery token", async () => {
    vi.mocked(api.get).mockResolvedValueOnce({
      data: { requestToken: "change-token" },
    });
    vi.mocked(api.post).mockResolvedValueOnce({ status: 204 });

    await replaceTemporaryPassword({
      newPassword: "NovaLozinka7#",
      confirmNewPassword: "NovaLozinka7#",
    });

    expect(api.get).toHaveBeenCalledWith("/auth/antiforgery");
    expect(api.post).toHaveBeenCalledWith(
      "/auth/mandatory-password-change",
      { newPassword: "NovaLozinka7#", confirmNewPassword: "NovaLozinka7#" },
      { headers: { "X-CSRF-TOKEN": "change-token" } },
    );
  });

  it("sends the current, new and confirmed password with a fresh anti-forgery token", async () => {
    vi.mocked(api.get).mockResolvedValueOnce({
      data: { requestToken: "voluntary-token" },
    });
    vi.mocked(api.post).mockResolvedValueOnce({ status: 204 });

    await changePassword({
      currentPassword: "Trenutna1!",
      newPassword: "NovaLozinka7#",
      confirmNewPassword: "NovaLozinka7#",
    });

    expect(api.get).toHaveBeenCalledWith("/auth/antiforgery");
    expect(api.post).toHaveBeenCalledWith(
      "/auth/password-change",
      {
        currentPassword: "Trenutna1!",
        newPassword: "NovaLozinka7#",
        confirmNewPassword: "NovaLozinka7#",
      },
      { headers: { "X-CSRF-TOKEN": "voluntary-token" } },
    );
    expect(vi.mocked(api.get).mock.invocationCallOrder[0]).toBeLessThan(
      vi.mocked(api.post).mock.invocationCallOrder[0],
    );
  });

  it("signs out with a freshly fetched anti-forgery token and no body", async () => {
    vi.mocked(api.get).mockResolvedValueOnce({
      data: { requestToken: "sign-out-token" },
    });
    vi.mocked(api.post).mockResolvedValueOnce({ status: 204 });

    await signOut();

    expect(api.get).toHaveBeenCalledWith("/auth/antiforgery");
    expect(api.post).toHaveBeenCalledWith(
      "/auth/sign-out",
      undefined,
      { headers: { "X-CSRF-TOKEN": "sign-out-token" } },
    );
    expect(vi.mocked(api.get).mock.invocationCallOrder[0]).toBeLessThan(
      vi.mocked(api.post).mock.invocationCallOrder[0],
    );
  });
});
