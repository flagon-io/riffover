import Stripe from "stripe";
import { support } from "@/lib/support";
import { env } from "./env";

/*
 * Pay what you want, through Stripe Checkout: the card form is Stripe's own page, and this server only
 * creates the session and reads it back. Nothing here is required: with no key, paying is off and every
 * call says so instead of throwing, and the download itself never depends on a payment.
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

/** A Checkout Session for `dollars` (already checked: whole, at least support.minPaid). */
export async function createCheckout(dollars: number, origin: string): Promise<CheckoutResult> {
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
                    name: "Riffover",
                    description: "Pay what you want. Riffover is open source: it's the same game at any price, and paying supports its development.",
                  },
                }),
          },
        },
      ],
      automatic_tax: { enabled: env.payments.automaticTax() },
      payment_intent_data: { description: "Riffover (pay what you want)" },
      metadata: { kind: "pay_what_you_want" },
      success_url: `${origin}/download/thanks?session_id={CHECKOUT_SESSION_ID}`,
      cancel_url: `${origin}/download`,
    });
    return session.url ? { ok: true, url: session.url } : { ok: false, reason: "error" };
  } catch (e) {
    console.error("[payments] checkout session failed:", e instanceof Error ? e.message : e);
    return { ok: false, reason: "error" };
  }
}

/** What a finished checkout paid, for the thank-you page. Null when it can't be read or isn't paid. */
export async function paidCheckout(sessionId: string): Promise<{ dollars: number } | null> {
  const s = stripe();
  if (!s || !/^cs_(test|live)_[A-Za-z0-9]+$/.test(sessionId)) return null;
  try {
    const session = await s.checkout.sessions.retrieve(sessionId);
    if (session.payment_status !== "paid" || session.metadata?.kind !== "pay_what_you_want") return null;
    return { dollars: Math.round((session.amount_subtotal ?? 0) / 100) };
  } catch {
    return null;
  }
}
