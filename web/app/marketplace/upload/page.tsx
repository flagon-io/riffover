import type { Metadata } from "next";
import { headers } from "next/headers";
import { connection } from "next/server";
import Link from "next/link";
import { redirect } from "next/navigation";
import { Suspense } from "react";
import { Spinner } from "@/components/forms";
import UploadForm from "@/components/marketplace/UploadForm";
import { Eyebrow } from "@/components/ui";
import { getCurrentUser } from "@/lib/server/session";

export const metadata: Metadata = { title: "Upload a song", robots: { index: false } };

export default function UploadPage() {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <div className="relative mx-auto max-w-3xl">
        <Eyebrow className="text-amber">Marketplace</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Upload a song</h1>
        <div className="mt-4 space-y-3 text-white/70">
          <p>
            Share a chart you made, with the song&apos;s audio if it&apos;s freely licensed. Audio is only accepted under an open license that lets anyone
            share it. If the music isn&apos;t, upload the chart on its own.
          </p>
          <p>
            Uploads are reviewed before they&apos;re listed. See the{" "}
            <Link href="/content-policy" className="font-bold text-amber underline-offset-4 hover:underline">
              content policy
            </Link>
            .
          </p>
        </div>
        <div className="mt-8 rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">
          <Suspense fallback={<Spinner />}>
            <Form />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

async function Form() {
  await connection();
  const user = await getCurrentUser(await headers());
  if (!user) redirect("/sign-in?next=/marketplace/upload");
  return <UploadForm username={user.displayUsername} />;
}
