import { hit } from "@/lib/server/rate-limit";
import { sameOrigin } from "@/lib/server/http";
import { createCheckout, paymentsEnabled } from "@/lib/server/payments";
import { parseAmount, support } from "@/lib/support";

/**
 * The download page's pay button: a plain form POST (works without JavaScript) that sends you to Stripe
 * Checkout, or back to the download page with a reason when it can't. Free downloads never come here.
 */
export async function POST(request: Request) {
  const origin = new URL(request.url).origin;
  const back = (pay: string) => Response.redirect(`${origin}/download?pay=${pay}#get`, 303);

  if (!sameOrigin(request)) return new Response("Cross-site request refused.", { status: 403 });
  if (!paymentsEnabled()) return back("unavailable");

  const form = await request.formData().catch(() => null);
  const amount = parseAmount(form?.get("amount"));
  if (!amount.ok || amount.dollars < support.minPaid) return back("amount");

  const ip = request.headers.get("x-forwarded-for")?.split(",")[0]?.trim() || "local";
  const limited = await hit(`checkout:${ip}`, 20, 3600).catch(() => ({ ok: true }) as const);
  if (!limited.ok) return back("busy");

  const checkout = await createCheckout(amount.dollars, origin);
  if (!checkout.ok) return back(checkout.reason);
  return Response.redirect(checkout.url, 303);
}
