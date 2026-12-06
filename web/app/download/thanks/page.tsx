import { Suspense } from "react";
import Link from "next/link";
import { DownloadNow } from "@/components/sections/Download";
import { pageMetadata } from "@/lib/meta";
import { paidCheckout } from "@/lib/server/payments";
import { formatDollars } from "@/lib/support";

export const metadata = {
  ...pageMetadata({ path: "/download/thanks", title: "Thanks", description: "Thanks for supporting Riffover. Your download is here.", image: "/download/opengraph-image" }),
  robots: { index: false },
};

type Search = Promise<Record<string, string | string[] | undefined>>;

/**
 * Where Stripe Checkout lands after a payment. The download is here whatever happened: the thanks line
 * reads the session when it can, and says a plain thank-you when it can't (no key, an old link, Stripe down).
 */
export default function Thanks({ searchParams }: { searchParams: Search }) {
  return (
    <section className="bg-night px-5 py-24 sm:py-32">
      <div className="mx-auto max-w-2xl text-center">
        <Suspense fallback={<Heading dollars={null} />}>
          <Paid searchParams={searchParams} />
        </Suspense>
        <p className="mx-auto mt-4 max-w-xl text-lg leading-relaxed text-white/65">
          Every bit goes into making Riffover better. Stripe emails your receipt. Your download is below, and it&apos;s yours to keep: the
          installed game updates itself.
        </p>
      </div>
      <div className="mt-12">
        <Suspense>
          <DownloadNow paid />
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
  const paid = typeof id === "string" ? await paidCheckout(id) : null;
  return <Heading dollars={paid?.dollars ?? null} />;
}

function Heading({ dollars }: { dollars: number | null }) {
  return (
    <>
      <p className="eyebrow text-[11px] text-amber">Thank you</p>
      <h1 className="mt-3 font-display text-5xl uppercase leading-none sm:text-6xl">
        {dollars ? `${formatDollars(dollars)}. You rock.` : "You rock."}
      </h1>
    </>
  );
}
