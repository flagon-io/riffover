"use client";

import { useState } from "react";
import PayWhatYouWant from "@/components/sections/PayWhatYouWant";
import { formatDollars, support } from "@/lib/support";

/**
 * Paying, apart from downloading: pick an amount and go to Stripe Checkout, which lands on the thank-you
 * page with the download. A plain form POST to /download/checkout, so it works without JavaScript too
 * (the amount field then posts the suggestion).
 */
export default function SupportForm() {
  const [amount, setAmount] = useState<number>(support.suggested);
  return (
    <form method="post" action="/download/checkout">
      <PayWhatYouWant amount={amount} onChange={setAmount} />
      <input type="hidden" name="amount" value={amount} />
      <button type="submit" className="btn btn-primary mt-6 w-full sm:w-auto sm:min-w-52">
        Pay {formatDollars(amount)}
      </button>
      <p className="mt-3 text-xs leading-relaxed text-white/60">Stripe takes the card and emails your receipt. You come back to a thank-you page with the download.</p>
    </form>
  );
}
