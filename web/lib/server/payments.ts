import Stripe from "stripe";
import { support } from "@/lib/support";
import { isRiffoverSupport, recordDonation, SUPPORT_TAG } from "./donations";
import { env } from "./env";

/*
 * Supporting Riffover (an optional tip; the game is free), through Stripe Checkout: the card form is Stripe's
 * own page, and this server only creates the session and reads it back. Nothing here is required: with no key,
 * support is off and every call says so instead of throwing, and the download itself never depends on it.
 * Completed payments are recorded for the SUPPORTER badge in lib/server/donations.ts.
 */

let client: { key: string; stripe: Stripe } | null = null;

function stripe(): Stripe | null {
  const key = env.payments.stripeKey();
  if (!key) return null;
  if (client?.key !== key) client = { key, stripe: new Stripe(key, { maxNetworkRetries: 1, timeout: 15_000, appInfo: { name: "riffover-web" } }) };
  return client.stripe;
}

export const paymentsEnabled = () => env.payments.stripeKey() !== undefined;

export type CheckoutResult = { ok: true; url: string } | { ok: false; reason: "unavailable" | "error" };

/** Who is signed in when checkout starts, so the payment links to their account straight away. */
export type CheckoutAccount = { id: string; email: string };

/**
 * A Checkout Session for `dollars` (already checked: whole, at least support.minPaid). Signed in, the account's
 * email is filled in and its id rides along (client_reference_id), so the donation links to it on completion.
 */
export async function createCheckout(dollars: number, origin: string, account: CheckoutAccount | null = null): Promise<CheckoutResult> {
  const s = stripe();
  if (!s) return { ok: false, reason: "unavailable" };
  const product = env.payments.productId();
  try {
    const session = await s.checkout.sessions.create({
      mode: "payment",
      submit_type: "pay",
      line_items: [
        {
          quantity: 1,
          price_data: {
            currency: support.currency,
            unit_amount: dollars * 100,
            ...(product
              ? { product }
              : {
                  product_data: {
                    name: "Support Riffover",
                    description: "A tip for Riffover, a free, open-source game. It unlocks nothing in the game: it keeps development going and adds a SUPPORTER badge to your profile.",
                  },
                }),
          },
        },
      ],
      automatic_tax: { enabled: env.payments.automaticTax() },
      // On the payment too, so payments can be filtered by game in Stripe.
      payment_intent_data: { description: "Support for Riffover", metadata: { ...SUPPORT_TAG } },
      metadata: { ...SUPPORT_TAG, ...(account ? { user_id: account.id } : {}) },
      ...(account ? { client_reference_id: account.id, customer_email: account.email } : {}),
      success_url: `${origin}/download/thanks?session_id={CHECKOUT_SESSION_ID}`,
      // Changed your mind: back to the support section of the download page.
      cancel_url: `${origin}/download#get`,
    });
    return session.url ? { ok: true, url: session.url } : { ok: false, reason: "error" };
  } catch (e) {
    console.error("[payments] checkout session failed:", e instanceof Error ? e.message : e);
    return { ok: false, reason: "error" };
  }
}

/**
 * What a finished checkout gave, for the thank-you page, and whether it's on an account. Records the donation
 * too (the webhook may not have arrived yet; the session id keeps it to one record). Null when it can't be read
 * or isn't a paid support checkout.
 */
export async function paidCheckout(sessionId: string): Promise<{ dollars: number; linked: boolean } | null> {
  const s = stripe();
  if (!s || !/^cs_(test|live)_[A-Za-z0-9]+$/.test(sessionId)) return null;
  let session: Stripe.Checkout.Session;
  try {
    session = await s.checkout.sessions.retrieve(sessionId);
  } catch {
    return null;
  }
  if (session.payment_status !== "paid" || !isRiffoverSupport(session)) return null;
  const recorded = await recordDonation(session).catch((e) => {
    console.error("[payments] recording from the thank-you page failed:", e instanceof Error ? e.message : e);
    return null;
  });
  return { dollars: Math.round((session.amount_subtotal ?? 0) / 100), linked: !!recorded?.userId };
}
