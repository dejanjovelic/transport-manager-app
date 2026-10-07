import { beforeEach, describe, expect, it, vi } from "vitest";
import { api } from "./api";
import { signIn } from "./authentication";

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
});
