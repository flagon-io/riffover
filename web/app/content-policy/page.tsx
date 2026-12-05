import Link from "next/link";
import { Eyebrow } from "@/components/ui";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/content-policy",
  title: "Content policy",
  description: "What can be shared on the Riffover marketplace, how uploads are reviewed, and how to ask for something to be taken down.",
});

const sections = [
  {
    title: "What you can upload",
    body: [
      "Charts you made, or have permission to share.",
      "Audio only when it's released under a license that lets anyone redistribute it: CC0, CC BY, CC BY-SA or MIT. Include the license file and a credit line that meets the license.",
      "If the music isn't openly licensed, upload the chart on its own. Players play along in their own music app.",
    ],
  },
  {
    title: "What you can't upload",
    body: [
      "Audio you don't have the right to share under an open license, including songs ripped from a store, a music app or a video.",
      "Anything that isn't a chart, audio, cover art, license or readme for the song.",
      "Cover art you don't have the right to use, and anything hateful, sexual or illegal.",
    ],
  },
  {
    title: "How review works",
    body: [
      "Every upload is checked automatically (file types, sizes, that the chart and audio are what they claim to be), then held for review by a person. Nothing is public until it's approved.",
      "Reviewers may reject an upload, with a reason, or remove a listing later. Accounts that keep uploading things they have no right to share lose the ability to upload.",
    ],
  },
] as const;

export default function ContentPolicy() {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <div className="relative mx-auto max-w-3xl">
        <Eyebrow className="text-amber">Marketplace</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Content policy</h1>
        <p className="mt-5 text-lg text-white/70">
          The marketplace is for charts and freely licensed music. Riffover only distributes audio that its license lets anyone share.
        </p>
        <div className="mt-10 space-y-6">
          {sections.map((s) => (
            <article key={s.title} className="rounded-2xl border border-white/10 bg-panel/60 p-6 sm:p-8">
              <h2 className="text-xl font-bold uppercase tracking-tight">{s.title}</h2>
              <ul className="mt-4 space-y-3 text-white/80">
                {s.body.map((b) => (
                  <li key={b} className="flex gap-3 leading-relaxed">
                    <span className="mt-2.5 size-1 shrink-0 rounded-full bg-white/40" />
                    {b}
                  </li>
                ))}
              </ul>
            </article>
          ))}
          <article id="takedown" className="rounded-2xl border border-amber/30 bg-panel/60 p-6 sm:p-8">
            <h2 className="text-xl font-bold uppercase tracking-tight">Takedown requests</h2>
            <p className="mt-4 leading-relaxed text-white/80">
              If something on the marketplace uses your work without permission, email{" "}
              <a href={`mailto:${site.contentEmail}`} className="font-bold text-amber underline-offset-4 hover:underline">
                {site.contentEmail}
              </a>{" "}
              with a link to the listing, what you own, and how to reach you. We take the listing down while we look into it, and reply as soon as we can.
            </p>
          </article>
        </div>
        <p className="mt-12">
          <Link href="/marketplace" className="text-sm font-bold uppercase tracking-[0.14em] text-amber hover:text-amber-hot">
            ← Marketplace
          </Link>
        </p>
      </div>
    </section>
  );
}
