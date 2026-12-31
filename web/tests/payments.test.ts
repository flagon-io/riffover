import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { parseAmount, support } from "@/lib/support";
import { type Jar, signUp } from "./helpers";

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
const post = (amount: string | null, origin: string | null = ORIGIN, jar?: Jar) => {
  const body = new FormData();
  if (amount !== null) body.set("amount", amount);
  const headers: Record<string, string> = origin ? { origin } : {};
  if (jar) headers.cookie = jar.header();
  return checkout(new Request(`${ORIGIN}/download/checkout`, { method: "POST", body, headers }));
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
    expect(location(res)).toBe(`${ORIGIN}/download?support=unavailable#get`);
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

  it("sends you to Stripe Checkout for the amount you picked, signed out: no account attached", async () => {
    const res = await post("12");
    expect(res.status).toBe(303);
    expect(location(res)).toBe("https://checkout.stripe.com/c/pay/cs_test_abc");
    const params = calls.create[0] as {
      mode: string;
      line_items: { price_data: { unit_amount: number; currency: string } }[];
      success_url: string;
      cancel_url: string;
      automatic_tax: { enabled: boolean };
      metadata: Record<string, string>;
      payment_intent_data: { metadata: Record<string, string> };
      client_reference_id?: string;
      customer_email?: string;
    };
    expect(params.mode).toBe("payment");
    expect(params.line_items[0].price_data).toMatchObject({ unit_amount: 1200, currency: "usd" });
    expect(params.success_url).toBe(`${ORIGIN}/download/thanks?session_id={CHECKOUT_SESSION_ID}`);
    // Cancelling goes back to the support section of the download page.
    expect(params.cancel_url).toBe(`${ORIGIN}/download#get`);
    expect(params.automatic_tax.enabled).toBe(false);
    expect(params.metadata).toEqual({ game: "riffover", kind: "support" });
    // The payment carries it too, and is booked against no product until one is set.
    expect(params.payment_intent_data.metadata).toEqual({ game: "riffover", kind: "support" });
    expect(params.line_items[0].price_data).not.toHaveProperty("product");
    expect(params.client_reference_id).toBeUndefined();
    expect(params.customer_email).toBeUndefined();
  });
  it("signed in, fills in the account's email and attaches its id, so the donation links straight away", async () => {
    const { jar, email } = await signUp("checkout-signed-in");
    const res = await post("10", ORIGIN, jar);
    expect(location(res)).toBe("https://checkout.stripe.com/c/pay/cs_test_abc");
    const params = calls.create[0] as { client_reference_id: string; customer_email: string; metadata: Record<string, string>; cancel_url: string };
    expect(params.customer_email).toBe(email);
    expect(params.client_reference_id).toMatch(/\S+/);
    expect(params.metadata).toEqual({ game: "riffover", kind: "support", user_id: params.client_reference_id });
    expect(params.cancel_url).toBe(`${ORIGIN}/download#get`);
  });
  it("books the payment against Riffover's Stripe product when one is set", async () => {
    vi.stubEnv("STRIPE_PRODUCT_ID", "prod_test123");
    await post("10");
    const { price_data } = (calls.create[0] as { line_items: { price_data: Record<string, unknown> }[] }).line_items[0];
    expect(price_data.product).toBe("prod_test123");
    expect(price_data).not.toHaveProperty("product_data");
  });
  it("turns on Stripe Tax only when asked", async () => {
    vi.stubEnv("STRIPE_AUTOMATIC_TAX", "1");
    await post("10");
    expect((calls.create[0] as { automatic_tax: { enabled: boolean } }).automatic_tax.enabled).toBe(true);
  });
  it("sends free and bad amounts back without calling Stripe", async () => {
    for (const amount of ["0", "9.99", "abc", null, "100000"]) {
      expect(location(await post(amount))).toBe(`${ORIGIN}/download?support=amount#get`);
    }
    expect(calls.create).toHaveLength(0);
  });
  it("refuses a cross-site post", async () => {
    expect((await post("10", "https://evil.example")).status).toBe(403);
    expect(calls.create).toHaveLength(0);
  });
  it("says so when Stripe fails, and keeps the free download", async () => {
    calls.fail = true;
    expect(location(await post("10"))).toBe(`${ORIGIN}/download?support=error#get`);
  });
  it("reads a paid session back, and nothing else", async () => {
    calls.retrieve = { payment_status: "paid", amount_subtotal: 1500, metadata: { game: "riffover", kind: "support" } };
    expect(await paidCheckout("cs_test_abc")).toEqual({ dollars: 15, linked: false });
    calls.retrieve = { payment_status: "unpaid", amount_subtotal: 1500, metadata: { game: "riffover", kind: "support" } };
    expect(await paidCheckout("cs_test_abc")).toBeNull();
    // Not support, another Flagon game's support, or support that doesn't say whose: none are ours.
    for (const metadata of [{ game: "riffover", kind: "something_else" }, { game: "another_game", kind: "support" }, { kind: "support" }]) {
      calls.retrieve = { payment_status: "paid", amount_subtotal: 1500, metadata };
      expect(await paidCheckout("cs_test_abc")).toBeNull();
    }
    expect(await paidCheckout("not-a-session")).toBeNull();
  });
});

describe("support copy", () => {
  it("never reads as a price", async () => {
    const { faqs, costAnswerFree } = await import("@/lib/content");
    const text = [...faqs.map((f) => f.a), costAnswerFree].join(" ");
    expect(text).not.toMatch(/pay what you want|discount|coupon|steam/i);
  });
});
