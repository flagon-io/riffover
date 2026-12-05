import Link from "next/link";
import { SectionHeading } from "@/components/ui";
import { releases } from "@/lib/changelog";
import { lanes, site } from "@/lib/site";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/changelog",
  title: "Changelog",
  description: "What's in each Riffover release, and what's coming next.",
});

const areaColors = [lanes.green, lanes.red, lanes.yellow, lanes.blue, lanes.orange];

export default function Changelog() {
  return (
    <section className="relative overflow-hidden bg-night px-5 py-24 sm:py-32">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <SectionHeading as="h1" eyebrow="Release history" title="Changelog" />
      <p className="reveal mx-auto mt-6 max-w-2xl text-center text-lg text-white/70">
        What changed in each build. Every commit is on{" "}
        <a href={`${site.repo}/commits/main`} rel="noopener" className="underline underline-offset-4 hover:text-white">
          GitHub
        </a>
        ; this is the version for players.
      </p>

      <ol className="mx-auto mt-16 max-w-3xl space-y-14">
        {releases.map((r) => (
          <li key={r.version} className="reveal relative grid gap-6 sm:grid-cols-[9rem_1fr]">
            <div className="sm:pt-1">
              <p className="font-display text-4xl text-white">v{r.version}</p>
              <p
                className={`mt-2 inline-flex items-center gap-2 whitespace-nowrap rounded-full px-2.5 py-1 text-[11px] font-bold uppercase tracking-[0.14em] ${r.status === "released" ? "bg-lane-green/15 text-lane-green" : "bg-amber/10 text-amber"}`}
              >
                <span className={`size-1.5 rounded-full ${r.status === "released" ? "bg-lane-green" : "animate-pulse bg-amber"}`} />
                {r.status === "released" && r.date ? new Date(r.date).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric" }) : "In development"}
              </p>
            </div>
            <article className="rounded-2xl border border-white/10 bg-panel/60 p-7 sm:p-8">
              <h2 className="text-2xl font-bold uppercase tracking-tight">{r.title}</h2>
              <p className="mt-2 leading-relaxed text-white/65">{r.summary}</p>
              <div className="mt-6 space-y-6">
                {r.groups.map((g, i) => (
                  <div key={g.area}>
                    <h3 className="flex items-center gap-2 text-xs font-bold uppercase tracking-[0.2em] text-white/60">
                      <span className="size-2.5 rounded-full" style={{ background: areaColors[i % areaColors.length] }} />
                      {g.area}
                    </h3>
                    <ul className="mt-3 space-y-2 text-white/80">
                      {g.items.map((item) => (
                        <li key={item} className="flex gap-3 leading-relaxed">
                          <span className="mt-2.5 size-1 shrink-0 rounded-full bg-white/40" />
                          {item}
                        </li>
                      ))}
                    </ul>
                  </div>
                ))}
              </div>
            </article>
          </li>
        ))}
      </ol>

      <p className="reveal mt-16 text-center">
        <Link href="/download" className="text-sm font-bold uppercase tracking-[0.14em] text-amber hover:text-amber-hot">
          ← Get Riffover
        </Link>
      </p>
    </section>
  );
}
