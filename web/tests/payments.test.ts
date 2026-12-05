import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { parseAmount, support } from "@/lib/support";

// Stripe is never called for real: the SDK is swapped for a stub that records what the route asked for.
const calls = vi.hoisted(() => ({ create: [] as unknown[], fail: false, retrieve: null as unknown }));
vi.mock("stripe", () => ({
  default: class {
    checkout = {
      sessions: {
        create: async (params: unknown) => {
          if (calls.fail) throw new Error("stripe is down");
          calls.create.push(params);
          return { url: "https://checkout.stripe.com/c/pay/cs_test_abc" };
        },
        retrieve: async () => calls.retrieve,
      },
    };
  },
}));

const { POST: checkout } = await import("@/app/download/checkout/route");
const { paidCheckout, paymentsEnabled } = await import("@/lib/server/payments");

const ORIGIN = "http://localhost:3100";
const post = (amount: string | null, origin: string | null = ORIGIN) => {
  const body = new FormData();
  if (amount !== null) body.set("amount", amount);
  return checkout(new Request(`${ORIGIN}/download/checkout`, { method: "POST", body, headers: origin ? { origin } : {} }));
};
const location = (res: Response) => res.headers.get("location");

describe("parseAmount", () => {
  it("takes whole dollars, with or without a $ or .00", () => {
    expect(parseAmount("10")).toEqual({ ok: true, dollars: 10 });
    expect(parseAmount("$5")).toEqual({ ok: true, dollars: 5 });
    expect(parseAmount("20.00")).toEqual({ ok: true, dollars: 20 });
    expect(parseAmount(0)).toEqual({ ok: true, dollars: 0 });
  });
  it("refuses cents, negatives, junk and too much", () => {
    for (const bad of ["9.99", "-5", "abc", "", "1e3", null, undefined, String(support.max + 1)]) expect(parseAmount(bad).ok).toBe(false);
  });
});

describe("checkout with no Stripe key", () => {
  beforeEach(() => vi.stubEnv("STRIPE_SECRET_KEY", ""));
  afterEach(() => vi.unstubAllEnvs());

  it("is switched off, and sends you back to the free download", async () => {
    expect(paymentsEnabled()).toBe(false);
    const res = await post("10");
    expect(res.status).toBe(303);
    expect(location(res)).toBe(`${ORIGIN}/download?pay=unavailable#get`);
  });
  it("ignores a malformed key instead of trying it", async () => {
    vi.stubEnv("STRIPE_SECRET_KEY", "pk_live_publishable_is_not_a_secret");
    expect(paymentsEnabled()).toBe(false);
  });
  it("reads no session", async () => {
    expect(await paidCheckout("cs_test_abc")).toBeNull();
  });
});

describe("checkout with a Stripe key", () => {
  beforeEach(() => {
    vi.stubEnv("STRIPE_SECRET_KEY", "sk_test_0123456789abcdef");
    calls.create = [];
    calls.fail = false;
  });
  afterEach(() => vi.unstubAllEnvs());

  it("sends you to Stripe Checkout for the amount you picked", async () => {
    const res = await post("12");
    expect(res.status).toBe(303);
    expect(location(res)).toBe("https://checkout.stripe.com/c/pay/cs_test_abc");
    const params = calls.create[0] as {
      mode: string;
      line_items: { price_data: { unit_amount: number; currency: string } }[];
      success_url: string;
      cancel_url: string;
      automatic_tax: { enabled: boolean };
      metadata: { kind: string };
    };
    expect(params.mode).toBe("payment");
    expect(params.line_items[0].price_data).toMatchObject({ unit_amount: 1200, currency: "usd" });
    expect(params.success_url).toBe(`${ORIGIN}/download/thanks?session_id={CHECKOUT_SESSION_ID}`);
    expect(params.cancel_url).toBe(`${ORIGIN}/download`);
    expect(params.automatic_tax.enabled).toBe(false);
    expect(params.metadata.kind).toBe("pay_what_you_want");
  });
  it("turns on Stripe Tax only when asked", async () => {
    vi.stubEnv("STRIPE_AUTOMATIC_TAX", "1");
    await post("10");
    expect((calls.create[0] as { automatic_tax: { enabled: boolean } }).automatic_tax.enabled).toBe(true);
  });
  it("sends free and bad amounts back without calling Stripe", async () => {
    for (const amount of ["0", "9.99", "abc", null, "100000"]) {
      expect(location(await post(amount))).toBe(`${ORIGIN}/download?pay=amount#get`);
    }
    expect(calls.create).toHaveLength(0);
  });
  it("refuses a cross-site post", async () => {
    expect((await post("10", "https://evil.example")).status).toBe(403);
    expect(calls.create).toHaveLength(0);
  });
  it("says so when Stripe fails, and keeps the free download", async () => {
    calls.fail = true;
    expect(location(await post("10"))).toBe(`${ORIGIN}/download?pay=error#get`);
  });
  it("reads a paid session back, and nothing else", async () => {
    calls.retrieve = { payment_status: "paid", amount_subtotal: 1500, metadata: { kind: "pay_what_you_want" } };
    expect(await paidCheckout("cs_test_abc")).toEqual({ dollars: 15 });
    calls.retrieve = { payment_status: "unpaid", amount_subtotal: 1500, metadata: { kind: "pay_what_you_want" } };
    expect(await paidCheckout("cs_test_abc")).toBeNull();
    expect(await paidCheckout("not-a-session")).toBeNull();
  });
});

describe("price copy", () => {
  afterEach(() => vi.unstubAllEnvs());
  it("says pay what you want only while paying is on, and free otherwise", async () => {
    const { priceSentence, priceClause } = await import("@/lib/server/price");
    vi.stubEnv("STRIPE_SECRET_KEY", "");
    expect(priceSentence()).toBe("Free to download.");
    expect(priceClause()).toBe("it's free");
    vi.stubEnv("STRIPE_SECRET_KEY", "rk_live_0123456789abcdef");
    expect(priceSentence()).toBe("Pay what you want, even nothing.");
  });
});
