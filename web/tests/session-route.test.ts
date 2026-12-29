import { beforeEach, describe, expect, it, vi } from "vitest";
import { GET, POST } from "@/app/auth/[...all]/route";

const { getAuth } = vi.hoisted(() => ({ getAuth: vi.fn(async () => ({ handler: async () => Response.json({ user: { username: "alice" } }) })) }));
vi.mock("@/lib/server/auth", () => ({ getAuth }));

const ask = (path: string, cookie?: string) => new Request(`https://www.riffover.com${path}`, { headers: cookie ? { cookie } : {} });

describe("GET /auth/get-session", () => {
  beforeEach(() => vi.clearAllMocks());

  it("answers null for a visitor with no session cookie, without touching the database", async () => {
    const res = await GET(ask("/auth/get-session", "theme=dark"));
    expect(res.status).toBe(200);
    expect(await res.json()).toBeNull();
    expect(getAuth).not.toHaveBeenCalled();
  });

  it.each(["riffover.session_token=abc", "__Secure-riffover.session_token=abc"])("asks Better Auth with %s", async (cookie) => {
    expect(await (await GET(ask("/auth/get-session", cookie))).json()).toEqual({ user: { username: "alice" } });
    expect(getAuth).toHaveBeenCalledOnce();
  });

  it("leaves every other endpoint to Better Auth", async () => {
    await GET(ask("/auth/ok"));
    await POST(new Request("https://www.riffover.com/auth/sign-in/username", { method: "POST" }));
    expect(getAuth).toHaveBeenCalledTimes(2);
  });
});
