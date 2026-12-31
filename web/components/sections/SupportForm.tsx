"use client";

import Link from "next/link";
import { useState } from "react";
import PaidTo from "@/components/sections/PaidTo";
import SupportAmount from "@/components/sections/SupportAmount";
import { authClient } from "@/lib/auth-client";
import { formatDollars, support } from "@/lib/support";

/**
 * Supporting Riffover, apart from downloading: pick an amount and go to Stripe Checkout, which lands on the
 * thank-you page. A plain form POST to /download/checkout, so it works without JavaScript too (the amount field
 * then posts the suggestion). Signed in, the route fills in the account's email and links the donation to it,
 * so the SUPPORTER badge is there straight away; the line under the button says which applies.
 */
export default function SupportForm({ notice = true }: { notice?: boolean }) {
  const [amount, setAmount] = useState<number>(support.suggested);
  const { data, isPending } = authClient.useSession();
  const name = data?.user ? ((data.user as { displayUsername?: string | null }).displayUsername ?? data.user.name) : null;
  return (
    <form method="post" action="/download/checkout">
      <SupportAmount amount={amount} onChange={setAmount} notice={notice} />
      <input type="hidden" name="amount" value={amount} />
      <button type="submit" className="btn btn-primary mt-6 w-full sm:w-auto sm:min-w-52">
        Chip in {formatDollars(amount)}
      </button>
      {/* Three lines reserved, so the signed-in line swapping in after load moves nothing. */}
      <p className="mt-3 min-h-15 text-xs leading-relaxed text-white/60" aria-live="polite">
        {isPending ? null : name ? (
          <>
            Signed in as <b className="text-white">{name}</b>: your SUPPORTER badge goes straight onto your account. Stripe takes the card and emails your
            receipt.
          </>
        ) : (
          <>
            Stripe takes the card and emails your receipt. Your SUPPORTER badge joins the account that verifies the email you give Stripe, or{" "}
            <Link href="/sign-in?next=%2Fdownload%23support" className="underline underline-offset-4 hover:text-white">
              sign in
            </Link>{" "}
            first.
          </>
        )}
      </p>
      <PaidTo className="mt-3" />
    </form>
  );
}
