import { Suspense } from "react";
import Link from "next/link";
import { connection } from "next/server";
import { DownloadNow } from "@/components/sections/Download";
import { pageMetadata } from "@/lib/meta";
import { paidCheckout } from "@/lib/server/payments";
import { formatDollars } from "@/lib/support";

export const metadata = {
  ...pageMetadata({ path: "/download/thanks", title: "Thanks", description: "Thanks for supporting Riffover. The download is here, free as ever.", image: "/download/opengraph-image" }),
  robots: { index: false },
};

type Search = Promise<Record<string, string | string[] | undefined>>;

/**
 * Where Stripe Checkout lands after someone supports Riffover. The download is here whatever happened: the
 * thanks line reads the session when it can (recording the donation, if the webhook hasn't yet), and says a
 * plain thank-you when it can't (no key, an old link, Stripe down).
 */
export default function Thanks({ searchParams }: { searchParams: Search }) {
  return (
    <section className="bg-night px-5 py-24 sm:py-32">
      <div className="mx-auto max-w-2xl text-center">
        <Suspense fallback={<Heading dollars={null} linked={null} />}>
          <Paid searchParams={searchParams} />
        </Suspense>
      </div>
      <div className="mt-12">
        <Suspense>
          <DownloadNow />
        </Suspense>
      </div>
      <p className="mt-6 text-center text-sm text-white/60">
        <Link href="/download#install" className="underline underline-offset-4 hover:text-white">
          How to install
        </Link>
      </p>
    </section>
  );
}

async function Paid({ searchParams }: { searchParams: Search }) {
  const id = (await searchParams).session_id;
  await connection(); // reading the session needs the clock (Stripe's client, the donation's dates): never while prerendering
  const paid = typeof id === "string" ? await paidCheckout(id) : null;
  return <Heading dollars={paid?.dollars ?? null} linked={paid ? paid.linked : null} />;
}

/** `linked`: the donation is on an account (true), isn't yet (false), or the session couldn't be read (null). */
function Heading({ dollars, linked }: { dollars: number | null; linked: boolean | null }) {
  return (
    <>
      <p className="eyebrow text-[11px] text-amber">Thank you</p>
      <h1 className="mt-3 font-display text-5xl uppercase leading-none sm:text-6xl">
        {dollars ? `${formatDollars(dollars)}. You rock.` : "You rock."}
      </h1>
      <p className="mx-auto mt-4 max-w-xl text-lg leading-relaxed text-white/65">
        Your support keeps Riffover going. Stripe emails your receipt.{" "}
        {linked === true ? (
          <>
            Your SUPPORTER badge is on your{" "}
            <Link href="/settings/support" className="text-amber underline underline-offset-4 hover:text-amber-hot">
              account
            </Link>
            .
          </>
        ) : (
          <>
            Verify the email you gave Stripe on a Riffover account, now or any time later, and your SUPPORTER badge shows up there.
          </>
        )}{" "}
        Riffover stays free, so here&apos;s the download again.
      </p>
    </>
  );
}
