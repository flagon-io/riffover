import { env } from "./env";

/*
 * What the site says about price follows whether paying is actually on (a Stripe key is set; see
 * lib/server/payments.ts). With a key: "pay what you want, even nothing". Without one the download page
 * offers the free download only, so the copy just says free and never promises a slider that isn't there.
 * Prerendered pages read this at build time, like every env value: change the key, then redeploy.
 */
export const payWhatYouWant = () => env.payments.stripeKey() !== undefined;

/** One short sentence, e.g. after a tagline. */
export const priceSentence = () => (payWhatYouWant() ? "Pay what you want, even nothing." : "Free to download.");

/** Mid-sentence, lower case: "Download it: pay what you want, even nothing, on Windows for now." */
export const priceClause = () => (payWhatYouWant() ? "pay what you want, even nothing" : "it's free");
