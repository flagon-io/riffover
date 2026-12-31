import { randomUUID } from "node:crypto";
import { and, asc, desc, eq, isNull } from "drizzle-orm";
import Stripe from "stripe";
import { awardBadge } from "./badges";
import { getDb } from "./db";
import { donation, user } from "./db/schema";
import { env } from "./env";

/*
 * Support payments, recorded so they can show a SUPPORTER badge (docs/payments.md). Stripe's webhook
 * (checkout.session.completed) is the source of truth; the thank-you page records the same session when it
 * reads it back, and the unique session id keeps the two from recording it twice.
 *
 * Linking a donation to an account, and nothing looser:
 * - the account that was signed in when checkout started (its id rides along as client_reference_id), or
 * - an account whose email matches the one Stripe collected and is *verified*: at donation time, and later
 *   whenever an account is made or verifies an address (lib/server/auth.ts calls linkDonationsToUser).
 * Unverified addresses never link: anyone can type any email at sign-up.
 *
 * Emails and amounts are private: only the donor sees their own history, in Settings → Support.
 */

/** The parts of a Stripe Checkout Session this reads (what the webhook and sessions.retrieve both carry). */
export type CheckoutSessionLike = {
  id?: string | null;
  payment_status?: string | null;
  status?: string | null;
  amount_subtotal?: number | null;
  amount_total?: number | null;
  currency?: string | null;
  client_reference_id?: string | null;
  customer_email?: string | null;
  customer_details?: { email?: string | null } | null;
  metadata?: Record<string, string> | null;
  created?: number | null;
};

/**
 * What this site's support checkouts carry in their metadata. The Stripe account is all of Flagon's, and its webhook
 * hears about every checkout on it, so the game is named: another game's donation must never count as ours.
 */
export const SUPPORT_TAG = { game: "riffover", kind: "support" } as const;

/** Whether a checkout is support for Riffover, made by this site. */
export const isRiffoverSupport = (session: Pick<CheckoutSessionLike, "metadata">) =>
  session.metadata?.game === SUPPORT_TAG.game && session.metadata.kind === SUPPORT_TAG.kind;

const normalizeEmail = (e: string | null | undefined) => {
  const v = e?.trim().toLowerCase();
  return v ? v : null;
};

export type Recorded = { donationId: string; userId: string | null; created: boolean };

/**
 * Records a paid support checkout, once per session, and links it when it can. Null for anything that isn't a
 * paid support checkout from this site (unpaid, another game's or kind, no id). Safe to call any number of times.
 */
export async function recordDonation(session: CheckoutSessionLike): Promise<Recorded | null> {
  if (!session.id || session.payment_status !== "paid" || !isRiffoverSupport(session)) return null;
  const db = await getDb();
  const email = normalizeEmail(session.customer_details?.email ?? session.customer_email);
  const amount = session.amount_subtotal ?? session.amount_total ?? 0;
  const createdAt = session.created ? new Date(session.created * 1000) : new Date();

  // The account signed in at checkout, if it still exists.
  const refId = session.client_reference_id ?? session.metadata?.user_id ?? null;
  const [signedIn] = refId ? await db.select({ id: user.id }).from(user).where(eq(user.id, refId)).limit(1) : [];

  const id = randomUUID();
  const inserted = await db
    .insert(donation)
    .values({
      id,
      stripeSessionId: session.id,
      amount,
      currency: (session.currency ?? "usd").toLowerCase(),
      email,
      userId: signedIn?.id ?? null,
      linkedAt: signedIn ? new Date() : null,
      createdAt,
    })
    .onConflictDoNothing({ target: donation.stripeSessionId })
    .returning({ id: donation.id });

  const [row] = await db.select().from(donation).where(eq(donation.stripeSessionId, session.id)).limit(1);
  if (!row) return null;

  let userId = row.userId;
  if (!userId && row.email) {
    const [owner] = await db
      .select({ id: user.id })
      .from(user)
      .where(and(eq(user.email, row.email), eq(user.emailVerified, true)))
      .limit(1);
    if (owner) {
      await db.update(donation).set({ userId: owner.id, linkedAt: new Date() }).where(and(eq(donation.id, row.id), isNull(donation.userId)));
      userId = owner.id;
    }
  }
  if (userId) await awardBadge(userId, "supporter", "donation", row.id, row.createdAt);
  return { donationId: row.id, userId, created: inserted.length > 0 };
}

/**
 * Links every unlinked donation made with `email` to the account, and awards SUPPORTER if it has any. Call only
 * once the account has proven it owns the address (a verified email). Returns how many it linked.
 */
export async function linkDonationsToUser(userId: string, email: string): Promise<number> {
  const address = normalizeEmail(email);
  if (!address) return 0;
  const db = await getDb();
  const linked = await db
    .update(donation)
    .set({ userId, linkedAt: new Date() })
    .where(and(eq(donation.email, address), isNull(donation.userId)))
    .returning({ id: donation.id });
  const [first] = await db.select({ id: donation.id, at: donation.createdAt }).from(donation).where(eq(donation.userId, userId)).orderBy(asc(donation.createdAt)).limit(1);
  if (first) await awardBadge(userId, "supporter", "donation", first.id, first.at);
  return linked.length;
}

/** An account's own donations, newest first: for Settings → Support only. */
export async function listDonations(userId: string) {
  const db = await getDb();
  return db
    .select({ id: donation.id, amount: donation.amount, currency: donation.currency, createdAt: donation.createdAt })
    .from(donation)
    .where(eq(donation.userId, userId))
    .orderBy(desc(donation.createdAt))
    .limit(200);
}

/* ---------- The webhook ---------- */

/** Events that mean a support checkout has been paid. Async methods (bank debits) finish with the second. */
const PAID_EVENTS = new Set(["checkout.session.completed", "checkout.session.async_payment_succeeded"]);

/**
 * Stripe's webhook: verifies the signature with STRIPE_WEBHOOK_SECRET over the raw body, then records paid
 * support checkouts. Without the secret it refuses (503) and records nothing, so a forged event can't get in.
 */
export async function handleStripeWebhook(rawBody: string, signature: string | null): Promise<Response> {
  const secret = env.payments.webhookSecret();
  if (!secret) return new Response("Webhook not configured.", { status: 503 });
  if (!signature) return new Response("Missing Stripe-Signature.", { status: 400 });

  let event: { type: string; data: { object: unknown } };
  try {
    event = await Stripe.webhooks.constructEventAsync(rawBody, signature, secret);
  } catch {
    return new Response("Bad signature.", { status: 400 });
  }

  if (PAID_EVENTS.has(event.type)) {
    try {
      await recordDonation(event.data.object as CheckoutSessionLike);
    } catch (e) {
      // A 500 makes Stripe retry later, which is what we want when the database is briefly away.
      console.error("[donations] recording failed:", e instanceof Error ? e.message : e);
      return new Response("Couldn't record it. Try again.", { status: 500 });
    }
  }
  return Response.json({ received: true });
}
