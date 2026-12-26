import Link from "next/link";
import { PageHero } from "@/components/PageHero";
import { formatBuildDate, getDevBuild } from "@/lib/builds";
import { releases } from "@/lib/changelog";
import { numbered, patchNotes } from "@/lib/patch-notes";
import { lanes, site } from "@/lib/site";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/changelog",
  title: "Changelog",
  description: "What changed in each Riffover build, and what's coming next.",
});

const areaColors = [lanes.green, lanes.red, lanes.yellow, lanes.blue, lanes.orange];

/** One entry: which build on the left, what's in it on the right. */
function Entry({ id, name, status, live, title, summary, groups }: {
  id?: string;
  name: string;
  status: string;
  /** Out already, rather than being worked on. */
  live: boolean;
  title: string;
  summary: string;
  groups: { area: string; items: string[] }[];
}) {
  return (
    <li id={id} className="reveal relative grid scroll-mt-28 gap-6 sm:grid-cols-[9rem_1fr]">
      <div className="sm:pt-1">
        <p className="font-display text-4xl text-white">{name}</p>
        <p
          className={`mt-2 inline-flex items-center gap-2 whitespace-nowrap cut-xs px-2.5 py-1 text-[11px] font-bold uppercase tracking-[0.14em] ${live ? "bg-lane-green/15 text-lane-green" : "bg-amber/10 text-amber"}`}
        >
          <span className={`size-1.5 rounded-full ${live ? "bg-lane-green" : "animate-pulse bg-amber"}`} />
          {status}
        </p>
      </div>
      <article className="panel p-7 sm:p-8">
        <h3 className="text-2xl font-bold uppercase tracking-tight">{title}</h3>
        <p className="mt-2 leading-relaxed text-white/65">{summary}</p>
        <div className="mt-6 space-y-6">
          {groups.map((g, i) => (
            <div key={g.area}>
              <h4 className="flex items-center gap-2 text-xs font-bold uppercase tracking-[0.2em] text-white/60">
                <span className="size-2.5 rounded-full" style={{ background: areaColors[i % areaColors.length] }} />
                {g.area}
              </h4>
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
  );
}

export default async function Changelog() {
  const builds = numbered(patchNotes, await getDevBuild());
  return (
    <>
      <PageHero
        glow="changelog"
        seed={53}
        eyebrow="Release history"
        title="Changelog"
        width="max-w-3xl"
        lede={
          <>
            What changed in each build. Every commit is on{" "}
            <a href={`${site.repo}/commits/main`} rel="noopener" className="underline underline-offset-4 hover:text-white">
              GitHub
            </a>
            ; this is the version for players.
          </>
        }
      />
      <section className="bg-night px-5 pt-6 pb-24 sm:pb-32">
      <h2 className="mx-auto mt-10 max-w-3xl text-xs font-bold uppercase tracking-[0.2em] text-white/60">Build by build</h2>
      <ol className="mx-auto mt-8 max-w-3xl space-y-14">
        {builds.map((n) => (
          <Entry
            key={n.build ?? "next"}
            id={n.build ? `build-${n.build}` : "next"}
            name={n.build ? `#${n.build}` : "Next"}
            status={n.build && n.date ? formatBuildDate(n.date) : "Coming"}
            live={!!n.build}
            title={n.title}
            summary={n.summary}
            groups={n.groups}
          />
        ))}
      </ol>
      <h2 className="mx-auto mt-24 max-w-3xl text-xs font-bold uppercase tracking-[0.2em] text-white/60">Everything so far</h2>
      <ol className="mx-auto mt-8 max-w-3xl space-y-14">
        {releases.map((r) => (
          <Entry
            key={r.version}
            name={`v${r.version}`}
            status={r.status === "released" && r.date ? formatBuildDate(r.date) : "In development"}
            live={r.status === "released"}
            title={r.title}
            summary={r.summary}
            groups={r.groups}
          />
        ))}
      </ol>

      <p className="reveal mt-16 text-center">
        <Link href="/download" className="text-sm font-bold uppercase tracking-[0.14em] text-amber hover:text-amber-hot">
          ← Get Riffover
        </Link>
      </p>
      </section>
    </>
  );
}
