import { randomUUID } from "node:crypto";
import path from "node:path";
import { eq } from "drizzle-orm";
import { beforeAll, describe, expect, it, vi } from "vitest";
import type { ProtocolSong } from "@/lib/explore/protocol";
import { fileStorage, getStorage, setStorage } from "@/lib/server/storage";
import { makeDotChart, makeMidi, makeSongIni } from "./fixtures";
import { signUp } from "./helpers";

/*
 * PUBLISH from the game's STUDIO, against PGlite: POST /me/charts (first publish waits for review, publishing
 * again updates the same listing, AUTO CHART versions are refused, chart only), GET /me/charts, DELETE
 * /me/charts/{id}, the charts:write scope, and what Explore's source says about an updated chart (version,
 * sha256, ?ids=).
 */

setStorage(fileStorage(path.join(import.meta.dirname, "..", ".data", `test-storage-${randomUUID()}`), "test-secret"));
vi.mock("@/lib/server/catalog", () => ({ getCatalog: async () => null }));
vi.mock("@/lib/server/chart-stats", () => ({
    catalogChartParts: async () => null,
    communityChartParts: async () => ({
        parts: { guitar: { expert: 4 } },
        bpm: 120,
    }),
}));

const { POST: startAuth } = await import("@/app/api/devices/authorizations/route");
const { POST: tokenRoute } = await import("@/app/api/devices/tokens/route");
const chartsRoute = await import("@/app/api/me/charts/route");
const chartRoute = await import("@/app/api/me/charts/[id]/route");
const { GET: songs } = await import("@/app/api/explore/songs/route");
const { decide } = await import("@/lib/server/devices");
const { getDb } = await import("@/lib/server/db");
const { deviceSession, submission, submissionFile, user } = await import("@/lib/server/db/schema");
const { ensureIndex, resetIndexClock } = await import("@/lib/server/explore-search");
const { AUTO_REFUSED, publishedIni } = await import("@/lib/server/published-charts");

const API = "http://localhost:3100/api";
type Handler = (r: Request) => Promise<Response>;
function call(handler: Handler, method: string, p: string, opts: { body?: unknown; token?: string } = {}) {
    const headers: Record<string, string> = {};
    if (opts.body !== undefined) headers["content-type"] = "application/json";
    if (opts.token) headers.authorization = `Bearer ${opts.token}`;
    return handler(
        new Request(`${API}${p}`, {
            method,
            headers,
            body: opts.body === undefined ? undefined : JSON.stringify(opts.body),
        }),
    );
}

type Tokens = { access_token: string; refresh_token: string; scope: string };
type Chart = {
    id: string;
    track_key: string;
    title: string;
    artist: string;
    status: string;
    reject_reason: string | null;
    version: number;
    version_sha256: string;
    how: string;
    revision: number;
    url: string;
    changed?: boolean;
    previous_version?: number | null;
};
type ErrorBody = { message: string; errors?: Record<string, string[]> };

async function signIn(username: string): Promise<Tokens & { userId: string }> {
    await signUp(username);
    const start = await call(startAuth, "POST", "/devices/authorizations", {
        body: { device_name: "Riffover on TEST-PC", platform: "windows" },
    });
    const s = (await start.json()) as {
        device_code: string;
        user_code: string;
    };
    const db = await getDb();
    const [u] = await db.select({ id: user.id }).from(user).where(eq(user.username, username));
    expect(await decide(u.id, s.user_code, true)).toBe(true);
    const done = await call(tokenRoute, "POST", "/devices/tokens", {
        body: {
            grant_type: "urn:ietf:params:oauth:grant-type:device_code",
            device_code: s.device_code,
        },
    });
    return { ...((await done.json()) as Tokens), userId: u.id };
}

const b64 = (bytes: Uint8Array) => Buffer.from(bytes).toString("base64");
const hex = (n: number) => n.toString(16).padStart(64, "0");
const KEY = "sample band|sample song|201";

function body(version: number, extra: Record<string, unknown> = {}) {
    return {
        track_key: KEY,
        title: "Sample Song",
        artist: "Sample Band",
        duration_sec: 201.4,
        version,
        version_sha256: hex(version),
        how: "take",
        rights_confirmed: true,
        chart: {
            format: "mid",
            data: b64(makeMidi([96, 97, 98, 60 + version])),
        },
        ini: {
            data: b64(
                makeSongIni({
                    name: "Sample Song",
                    artist: "Sample Band",
                    charter: "Riffover",
                    riffover_origin: "authored",
                    riffover_charter: "riffover-take",
                    riffover_source_app: "Some Player",
                }),
            ),
        },
        ...extra,
    };
}

async function publish(token: string, b: unknown) {
    return call(chartsRoute.POST, "POST", "/me/charts", { body: b, token });
}

let alice: Tokens & { userId: string };
let bob: Tokens & { userId: string };
let listingId = "";

beforeAll(async () => {
    alice = await signIn("publish-alice");
    bob = await signIn("publish-bob");
});

describe("publishing a chart", () => {
    it("needs a token with charts:write", async () => {
        expect(alice.scope.split(" ")).toContain("charts:write");
        expect(
            (
                await call(chartsRoute.POST, "POST", "/me/charts", {
                    body: body(1),
                })
            ).status,
        ).toBe(401);
        const db = await getDb();
        await db.update(deviceSession).set({ scope: "scores:write profile:read" }).where(eq(deviceSession.userId, bob.userId));
        const refused = await publish(bob.access_token, body(1));
        expect(refused.status).toBe(403);
        expect(((await refused.json()) as ErrorBody).message).toContain("charts:write");
        // A refresh brings an older session's scope up to date.
        const next = (await (
            await call(tokenRoute, "POST", "/devices/tokens", {
                body: {
                    grant_type: "refresh_token",
                    refresh_token: bob.refresh_token,
                },
            })
        ).json()) as Tokens;
        expect(next.scope.split(" ")).toContain("charts:write");
        bob = { ...bob, ...next };
    });

    it("publishes a version: chart only, waiting for review", async () => {
        const res = await publish(alice.access_token, body(3));
        expect(res.status).toBe(201);
        const c = (await res.json()) as Chart;
        expect(c).toMatchObject({
            track_key: KEY,
            title: "Sample Song",
            status: "pending",
            version: 3,
            how: "take",
            revision: 1,
            changed: true,
            previous_version: null,
        });
        expect(c.url).toBe(`http://localhost:3100/explore/${c.id}`);
        listingId = c.id;
        const db = await getDb();
        const [row] = await db.select().from(submission).where(eq(submission.id, c.id));
        expect(row).toMatchObject({
            licenseId: "chart-only",
            chartAuthor: "publish-alice",
            audioRightsConfirmed: false,
            chartOrigin: "authored",
        });
        const files = await db.select().from(submissionFile).where(eq(submissionFile.submissionId, c.id));
        expect(files.map((f) => f.role).sort()).toEqual(["chart", "ini"]);
        expect(files.every((f) => f.sha256 && f.storageKey.startsWith(`submissions/${c.id}/r1/`))).toBe(true);
        // The song.ini as published: the listing's names and charter, not which music app it was charted along to.
        const ini = new TextDecoder().decode((await getStorage().get(files.find((f) => f.role === "ini")!.storageKey))!);
        expect(ini).toContain("charter = publish-alice");
        expect(ini).toContain("riffover_charter = riffover-take");
        expect(ini).not.toContain("riffover_source_app");
    });

    it("answers unchanged when that version is already published", async () => {
        const res = await publish(alice.access_token, body(3));
        expect(res.status).toBe(200);
        expect((await res.json()) as Chart).toMatchObject({
            id: listingId,
            version: 3,
            revision: 1,
            changed: false,
        });
    });

    it("refuses AUTO CHART versions, by `how` and by the song.ini", async () => {
        const byHow = await publish(alice.access_token, body(4, { how: "auto" }));
        expect(byHow.status).toBe(422);
        expect(((await byHow.json()) as ErrorBody).message).toBe(AUTO_REFUSED);
        const byIni = await publish(
            alice.access_token,
            body(4, {
                ini: {
                    data: b64(
                        makeSongIni({
                            name: "x",
                            riffover_origin: "generated",
                            riffover_charter: "riffover-learn",
                        }),
                    ),
                },
            }),
        );
        expect(byIni.status).toBe(422);
        expect(((await byIni.json()) as ErrorBody).message).toBe(AUTO_REFUSED);
    });

    it("is chart only: audio is refused, and the chart must be one the game plays", async () => {
        const audio = await publish(alice.access_token, body(4, { audio: { data: "AAAA" } }));
        expect(audio.status).toBe(422);
        expect(((await audio.json()) as ErrorBody).errors?.audio?.[0]).toMatch(/audio is never uploaded/);
        const junk = await publish(
            alice.access_token,
            body(4, {
                chart: {
                    format: "mid",
                    data: b64(new TextEncoder().encode("not a midi file")),
                },
            }),
        );
        expect(junk.status).toBe(422);
        const noRights = await publish(alice.access_token, body(4, { rights_confirmed: false }));
        expect(noRights.status).toBe(422);
        const badKey = await publish(alice.access_token, body(4, { track_key: "no pipes" }));
        expect(((await badKey.json()) as ErrorBody).errors?.track_key).toBeDefined();
    });

    it("publishing a newer version updates the same listing, and an approved one stays on Explore", async () => {
        const db = await getDb();
        await db.update(submission).set({ status: "approved", reviewedAt: new Date() }).where(eq(submission.id, listingId));
        const res = await publish(
            alice.access_token,
            body(5, {
                how: "edit",
                chart: { format: "chart", data: b64(makeDotChart()) },
            }),
        );
        expect(res.status).toBe(200);
        const c = (await res.json()) as Chart;
        expect(c).toMatchObject({
            id: listingId,
            status: "approved",
            version: 5,
            how: "edit",
            revision: 2,
            changed: true,
            previous_version: 3,
        });
        const files = await db.select().from(submissionFile).where(eq(submissionFile.submissionId, listingId));
        expect(files.map((f) => f.filename).sort()).toEqual(["notes.chart", "song.ini"]);
        expect(files.every((f) => f.storageKey.startsWith(`submissions/${listingId}/r2/`))).toBe(true);
        // The old revision's files are gone from storage.
        expect(await getStorage().head(`submissions/${listingId}/r1/notes.mid`)).toBeNull();
    });

    it("Explore's source says which version is out, and finds listings by id for update checks", async () => {
        resetIndexClock();
        await ensureIndex(true);
        const res = await songs(new Request(`http://localhost:3100/api/explore/songs?ids=${listingId},nope`));
        expect(res.status).toBe(200);
        const page = (await res.json()) as { items: ProtocolSong[] };
        expect(page.items.map((s) => s.id)).toEqual([listingId]);
        const song = page.items[0];
        expect(song.version).toBe(5);
        expect(song.files.find((f) => f.role === "chart")?.format).toBe("chart");
        const bad = await songs(new Request(`http://localhost:3100/api/explore/songs?ids=${encodeURIComponent("bad id!")}`));
        expect(bad.status).toBe(422);
    });

    it("a rejected listing goes back to review with the new chart", async () => {
        const db = await getDb();
        await db.update(submission).set({ status: "rejected", rejectReason: "Wrong song." }).where(eq(submission.id, listingId));
        const c = (await (await publish(alice.access_token, body(6))).json()) as Chart;
        expect(c).toMatchObject({
            id: listingId,
            status: "pending",
            reject_reason: null,
            version: 6,
            revision: 3,
        });
    });

    it("lists the player's published charts, and only theirs", async () => {
        const mine = (await (
            await call(chartsRoute.GET, "GET", "/me/charts", {
                token: alice.access_token,
            })
        ).json()) as { charts: Chart[] };
        expect(mine.charts.map((c) => [c.id, c.version])).toEqual([[listingId, 6]]);
        const theirs = (await (
            await call(chartsRoute.GET, "GET", "/me/charts", {
                token: bob.access_token,
            })
        ).json()) as { charts: Chart[] };
        expect(theirs.charts).toEqual([]);
    });

    it("takes a chart down, only for its publisher", async () => {
        expect((await call(chartRoute.DELETE, "DELETE", `/me/charts/${listingId}`, { token: bob.access_token })).status).toBe(404);
        expect((await call(chartRoute.DELETE, "DELETE", `/me/charts/${listingId}`, { token: alice.access_token })).status).toBe(204);
        const db = await getDb();
        expect(await db.select().from(submission).where(eq(submission.id, listingId))).toEqual([]);
        expect((await call(chartRoute.DELETE, "DELETE", `/me/charts/${listingId}`, { token: alice.access_token })).status).toBe(404);
    });
});

describe("the published song.ini", () => {
    it("sets the listing's names and charter, keeps the rest, and leaves out the music app", () => {
        const ini = new TextDecoder().decode(
            publishedIni(
                new TextEncoder().encode(
                    "[song]\nname = Old\nartist = Old\ncharter = Riffover\ndelay = 120\nriffover_source_app = Some Player\nriffover_listing = x\n",
                ),
                { title: "T", artist: "A", durationSec: 10 },
                "Jo",
            ),
        );
        expect(ini).toBe("[song]\nname = T\nartist = A\ncharter = Jo\nsong_length = 10000\ndelay = 120\n");
    });
});
