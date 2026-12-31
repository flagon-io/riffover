import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";
import path from "node:path";
import { eq, sql } from "drizzle-orm";
import Stripe from "stripe";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { POST as webhook } from "@/app/download/webhook/route";
import { GET as playerRoute } from "@/app/api/players/[username]/route";
import { listBadges } from "@/lib/server/badges";
import { getDb, migrationsFolder } from "@/lib/server/db";
import { donation, submission, user, userBadge } from "@/lib/server/db/schema";
import { type CheckoutSessionLike, listDonations, recordDonation } from "@/lib/server/donations";
import { getCurrentUser } from "@/lib/server/session";
import { review } from "@/lib/server/submissions";
import { authCall, Jar, ORIGIN, request, sentEmails, signUp } from "./helpers";

// Never a real secret: Stripe's own helper signs test events with it, the way Stripe signs real ones.
const SECRET = "whsec_test0123456789abcdefghijklmnop";

/** A paid support checkout, as Stripe sends it in checkout.session.completed. */
function session(over: Partial<CheckoutSessionLike> = {}): CheckoutSessionLike {
  return {
    id: `cs_test_${randomUUID().replace(/-/g, "")}`,
    payment_status: "paid",
    status: "complete",
    amount_subtotal: 1000,
    amount_total: 1000,
    currency: "usd",
    customer_details: { email: "someone@example.com" },
    metadata: { game: "riffover", kind: "support" },
    created: Math.floor(Date.now() / 1000),
    ...over,
  };
}

function event(object: CheckoutSessionLike, type = "checkout.session.completed") {
  return JSON.stringify({ id: `evt_${randomUUID()}`, object: "event", type, data: { object } });
}

function send(payload: string, signature: string | null = Stripe.webhooks.generateTestHeaderString({ payload, secret: SECRET })) {
  return webhook(new Request(`${ORIGIN}/download/webhook`, { method: "POST", body: payload, headers: signature ? { "stripe-signature": signature } : {} }));
}

async function donationsFor(sessionId: string) {
  const db = await getDb();
  return db.select().from(donation).where(eq(donation.stripeSessionId, sessionId));
}

async function idOf(jar: Jar) {
  return (await getCurrentUser(request("/", { jar }).headers))!.id;
}

const badgeIds = async (userId: string) => (await listBadges(userId)).map((b) => b.id);

describe("Stripe webhook without a signing secret", () => {
  beforeEach(() => vi.stubEnv("STRIPE_WEBHOOK_SECRET", ""));
  afterEach(() => vi.unstubAllEnvs());

  it("refuses every event and records nothing", async () => {
    const s = session();
    const res = await send(event(s));
    expect(res.status).toBe(503);
    expect(await donationsFor(s.id!)).toHaveLength(0);
  });
});

describe("Stripe webhook", () => {
  beforeEach(() => vi.stubEnv("STRIPE_WEBHOOK_SECRET", SECRET));
  afterEach(() => vi.unstubAllEnvs());

  it("refuses a missing, forged or stale signature", async () => {
    const s = session();
    const payload = event(s);
    expect((await send(payload, null)).status).toBe(400);
    expect((await send(payload, Stripe.webhooks.generateTestHeaderString({ payload, secret: "whsec_someoneelse0123456789" }))).status).toBe(400);
    const tampered = payload.replace('"amount_subtotal":1000', '"amount_subtotal":1');
    expect((await send(tampered, Stripe.webhooks.generateTestHeaderString({ payload, secret: SECRET }))).status).toBe(400);
    const old = Math.floor(Date.now() / 1000) - 3600;
    expect((await send(payload, Stripe.webhooks.generateTestHeaderString({ payload, secret: SECRET, timestamp: old }))).status).toBe(400);
    expect(await donationsFor(s.id!)).toHaveLength(0);
  });

  it("records a paid support checkout once, however often it arrives, and from the thank-you page too", async () => {
    const s = session({ customer_details: { email: "Repeat.Donor@Example.com" }, amount_subtotal: 1200 });
    const payload = event(s);
    expect((await send(payload)).status).toBe(200);
    expect((await send(payload)).status).toBe(200);
    const again = await recordDonation(s); // the thank-you page reading the same session
    expect(again?.created).toBe(false);
    const rows = await donationsFor(s.id!);
    expect(rows).toHaveLength(1);
    expect(rows[0]).toMatchObject({ amount: 1200, currency: "usd", email: "repeat.donor@example.com", userId: null });
  });

  it("ignores unpaid sessions, other checkouts and other events", async () => {
    const unpaid = session({ payment_status: "unpaid" });
    const other = session({ metadata: { game: "riffover", kind: "something_else" } });
    // The Stripe account is all of Flagon's: other games' donations arrive here too.
    const otherGame = session({ metadata: { game: "another_game", kind: "support" } });
    const untagged = session({ metadata: { kind: "support" } });
    const expired = session();
    expect((await send(event(unpaid))).status).toBe(200);
    for (const s of [other, otherGame, untagged]) expect((await send(event(s))).status).toBe(200);
    expect((await send(event(expired, "checkout.session.expired"))).status).toBe(200);
    for (const s of [unpaid, other, otherGame, untagged, expired]) expect(await donationsFor(s.id!)).toHaveLength(0);
  });

  it("records an async payment when it succeeds", async () => {
    const s = session();
    expect((await send(event(s, "checkout.session.async_payment_succeeded"))).status).toBe(200);
    expect(await donationsFor(s.id!)).toHaveLength(1);
  });

  it("links to the account signed in at checkout, whatever email was typed, and awards SUPPORTER", async () => {
    const { jar } = await signUp("signed-in-donor");
    const id = await idOf(jar);
    const s = session({ client_reference_id: id, metadata: { game: "riffover", kind: "support", user_id: id }, customer_details: { email: "another-address@example.com" } });
    expect((await send(event(s))).status).toBe(200);
    const [row] = await donationsFor(s.id!);
    expect(row.userId).toBe(id);
    expect(await badgeIds(id)).toContain("supporter");
    expect((await listDonations(id)).map((d) => d.amount)).toEqual([1000]);
  });

  it("links by email to an account whose address is verified", async () => {
    const { jar, email } = await signUp("verified-donor");
    const id = await idOf(jar);
    expect(await badgeIds(id)).not.toContain("supporter");
    const s = session({ customer_details: { email: email.toUpperCase() } });
    expect((await send(event(s))).status).toBe(200);
    expect((await donationsFor(s.id!))[0].userId).toBe(id);
    expect(await badgeIds(id)).toContain("supporter");
  });
});

describe("linking donations made before an account", () => {
  it("links when a new account verifies the address, and never before", async () => {
    const email = "later-account@example.com";
    const first = await recordDonation(session({ customer_details: { email } }));
    const second = await recordDonation(session({ customer_details: { email }, amount_subtotal: 500 }));
    expect(first?.userId).toBeNull();
    expect(second?.userId).toBeNull();

    // Sign up, but don't follow the verification link yet: an unverified address links nothing.
    const jar = new Jar();
    const res = await authCall("/sign-up/email", { email, password: "correct horse battery", name: "later-account", username: "later-account", country: "US" }, jar);
    expect(res.ok).toBe(true);
    const db = await getDb();
    const [u] = await db.select().from(user).where(eq(user.email, email));
    expect(u.emailVerified).toBe(false);
    expect(await listDonations(u.id)).toHaveLength(0);
    expect(await badgeIds(u.id)).not.toContain("supporter");

    // A donation made with an unverified account's address stays unlinked too.
    const meanwhile = await recordDonation(session({ customer_details: { email } }));
    expect(meanwhile?.userId).toBeNull();

    // Verifying the address links all three and awards SUPPORTER.
    const link = [...sentEmails].reverse().find((m) => m.to === email)?.text.match(/https?:\/\/\S+/)?.[0];
    expect(link).toBeTruthy();
    const url = new URL(link!);
    await authCall(`${url.pathname.replace(/^\/auth/, "")}${url.search}`, undefined, jar);
    const [after] = await db.select().from(user).where(eq(user.email, email));
    expect(after.emailVerified).toBe(true);
    expect(await listDonations(u.id)).toHaveLength(3);
    expect(await badgeIds(u.id)).toContain("supporter");
  });

  it("doesn't link someone else's donation to an account with a different address", async () => {
    const { jar } = await signUp("different-address");
    const id = await idOf(jar);
    await recordDonation(session({ customer_details: { email: "not-them@example.com" } }));
    expect(await listDonations(id)).toHaveLength(0);
  });
});

describe("badges", () => {
  it("gives every new account PRE-ALPHA PLAYER while in pre-alpha", async () => {
    const { jar } = await signUp("new-in-pre-alpha");
    expect(await badgeIds(await idOf(jar))).toEqual(["pre-alpha"]);
  });

  it("makes a player a PUBLISHER when a reviewer approves their listing, and only then", async () => {
    const { jar } = await signUp("would-be-publisher");
    const id = await idOf(jar);
    const db = await getDb();
    const sub = randomUUID();
    await db.insert(submission).values({ id: sub, userId: id, status: "pending", title: "Song", artist: "Band", chartAuthor: "would-be-publisher", licenseId: "cc-by-4.0", credit: "x" });
    const admin = (await getCurrentUser(request("/", { jar }).headers))!;
    expect((await review(admin, sub, "reject", "Needs work")).ok).toBe(true);
    expect(await badgeIds(id)).not.toContain("publisher");
    expect((await review(admin, sub, "approve")).ok).toBe(true);
    expect(await badgeIds(id)).toContain("publisher");
    // Approving again doesn't award it twice.
    expect((await review(admin, sub, "approve")).ok).toBe(true);
    expect((await listBadges(id)).filter((b) => b.id === "publisher")).toHaveLength(1);
  });

  it("shows on the players API, without amounts or emails", async () => {
    const { jar, email } = await signUp("api-supporter");
    const id = await idOf(jar);
    await recordDonation(session({ client_reference_id: id, customer_details: { email } }));
    const res = await playerRoute(new Request("http://localhost:3100/api/players/api-supporter"));
    const body = (await res.json()) as { badges: { id: string; name: string; awarded_at: string }[] };
    expect(body.badges.map((b) => b.id)).toEqual(["supporter", "pre-alpha"]);
    expect(body.badges[0].name).toBe("Supporter");
    expect(JSON.stringify(body)).not.toContain(email);
    expect(JSON.stringify(body)).not.toMatch(/amount|1000/);
  });
});

describe("PRE-ALPHA PLAYER for accounts made before badges", () => {
  it("is given once, dated when the account was made", async () => {
    const { jar } = await signUp("before-badges");
    const id = await idOf(jar);
    const db = await getDb();
    await db.delete(userBadge).where(eq(userBadge.userId, id));
    expect(await badgeIds(id)).toEqual([]);
    const backfill = sql.raw(readFileSync(path.join(migrationsFolder, "0014_pre_alpha_badges.sql"), "utf8"));
    await db.execute(backfill);
    await db.execute(backfill); // again changes nothing
    const [account] = await db.select().from(user).where(eq(user.id, id));
    const badges = await listBadges(id);
    expect(badges.map((b) => b.id)).toEqual(["pre-alpha"]);
    expect(badges[0].awardedAt).toEqual(account.createdAt);
  });
});
