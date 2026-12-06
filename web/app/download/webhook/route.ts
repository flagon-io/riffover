import { handleStripeWebhook } from "@/lib/server/donations";

/**
 * Stripe's webhook for support payments (docs/payments.md#the-webhook): https://www.riffover.com/download/webhook,
 * sending checkout.session.completed and checkout.session.async_payment_succeeded. The body is read raw, since
 * the signature covers its exact bytes.
 */
export async function POST(request: Request) {
  return handleStripeWebhook(await request.text(), request.headers.get("stripe-signature"));
}
