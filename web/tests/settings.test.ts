import { describe, expect, it } from "vitest";
import { GET as exportScores } from "@/app/settings/scores/export/route";
import { describeUserAgent, listBrowserSessions, revokeBrowserSession } from "@/lib/server/browser-sessions";
import { getCurrentUser } from "@/lib/server/session";
import { authCall, Jar, request, signUp } from "./helpers";

describe("settings: download my data", () => {
  it("needs a session", async () => {
    const res = await exportScores(request("/settings/scores/export"));
    expect(res.status).toBe(401);
  });

  it("sends the player's scores as a JSON attachment", async () => {
    const { jar } = await signUp("exporter");
    const res = await exportScores(request("/settings/scores/export", { jar }));
    expect(res.status).toBe(200);
    expect(res.headers.get("content-type")).toMatch(/application\/json/);
    expect(res.headers.get("content-disposition")).toMatch(/^attachment; filename="riffover-scores-exporter-\d{4}-\d{2}-\d{2}\.json"$/);
    expect(res.headers.get("cache-control")).toContain("no-store");
    const body = (await res.json()) as { username: string; plays: unknown[] };
    expect(body.username).toBe("exporter");
    expect(body.plays).toEqual([]);
  });
});

describe("settings: browser sessions", () => {
  it("lists a player's own sign-ins and signs one out without touching anyone else's", async () => {
    const { jar, password } = await signUp("two-browsers");
    const other = new Jar();
    expect((await authCall("/sign-in/username", { username: "two-browsers", password }, other)).status).toBe(200);
    const stranger = await signUp("stranger-sessions");

    const me = (await getCurrentUser(request("/", { jar }).headers))!;
    const them = (await getCurrentUser(request("/", { jar: stranger.jar }).headers))!;
    const mine = await listBrowserSessions(me.id);
    expect(mine.length).toBeGreaterThanOrEqual(2);

    const [theirs] = await listBrowserSessions(them.id);
    expect(await revokeBrowserSession(me.id, theirs.id)).toBe(false);
    expect(await getCurrentUser(request("/", { jar: stranger.jar }).headers)).not.toBeNull();

    const current = (await (await authCall("/get-session", undefined, other)).json()) as { session: { id: string } };
    expect(await revokeBrowserSession(me.id, current.session.id)).toBe(true);
    expect(await getCurrentUser(request("/", { jar: other }).headers)).toBeNull();
    expect(await getCurrentUser(request("/", { jar }).headers)).not.toBeNull();
  });

  it("names browsers plainly", () => {
    expect(describeUserAgent("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36")).toBe("Chrome on Windows");
    expect(describeUserAgent("Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0) Gecko/20100101 Firefox/140.0")).toBe("Firefox on macOS");
    expect(describeUserAgent("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1")).toBe("Safari on iOS");
    expect(describeUserAgent("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0 Safari/537.36 Edg/140.0")).toBe("Edge on Windows");
    expect(describeUserAgent(null)).toBeNull();
  });
});
