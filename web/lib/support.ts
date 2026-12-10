/**
 * Supporting Riffover: the download is free and it's the whole game. Under it, the download page (and Settings ->
 * Support) take an optional tip, starting on a suggested amount. A tip unlocks nothing in the game: it keeps
 * development going and earns the SUPPORTER badge. Never call it a price.
 * Shared by the support form (client) and the checkout route (server).
 */
export const support = {
  currency: "usd",
  /** Where the slider starts. */
  suggested: 10,
  /** One-tap amounts next to the slider. */
  picks: [5, 10, 20],
  /** The slider's top end. The number field goes higher, up to `max`. */
  sliderMax: 30,
  /** The most one checkout takes, in dollars: generous, so anyone can give what they like. Card testing is held off by the rate limit, not this. */
  max: 5000,
  /** The smallest tip: card fees eat anything under a dollar, and Stripe won't charge under $0.50. */
  minPaid: 1,
} as const;

export type AmountCheck = { ok: true; dollars: number } | { ok: false; message: string };

/** Whole dollars from 0 to `support.max`. Zero is fine here: the caller decides what free means. */
export function parseAmount(raw: unknown): AmountCheck {
  const s = typeof raw === "number" ? String(raw) : typeof raw === "string" ? raw.trim().replace(/^\$/, "") : "";
  if (!/^\d{1,4}(\.0{1,2})?$/.test(s)) return { ok: false, message: "Pick a whole-dollar amount." };
  const dollars = Number.parseInt(s, 10);
  if (dollars > support.max) return { ok: false, message: `The most one checkout takes is $${support.max}.` };
  if (dollars > 0 && dollars < support.minPaid) return { ok: false, message: `Amounts start at $${support.minPaid}.` };
  return { ok: true, dollars };
}

export const formatDollars = (dollars: number) => `$${dollars}`;
