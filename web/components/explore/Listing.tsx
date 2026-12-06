import Link from "next/link";
import type { ReactNode } from "react";
import { Button } from "@/components/ui";
import { contentsLine, formatLabel, formatLength, formatSize, freeToKeep, kindCopy, type ExploreItem } from "@/lib/explore/listings";
import { chartLine, Cover, DifficultyTable, KeepBadge, KindTag, sourceLabel, StatRow } from "./Bits";
import CopyButton from "./CopyButton";
import { priceClause } from "@/lib/server/price";
import { type Rating, ratingCount, upPercent } from "@/lib/explore/ratings";

/** "94% · Liked by 210 ratings" in the stat row, or "— · No ratings yet". */
function ratingStat(r: Rating) {
  const pct = upPercent(r);
  const n = ratingCount(r);
  return pct === null ? { value: "—", label: "No ratings yet" } : { value: `${pct}%`, label: `Liked · ${n.toLocaleString("en-US")} rating${n === 1 ? "" : "s"}` };
}

/**
 * A listing page in the game's console language: the song card from FREE SONGS (eyebrow, Anton title,
 * stat row, details table), with the cover big on the left.
 */

/** The "Open in Riffover" button, the download link next to it, and what to do if nothing happens. */
export function OpenInRiffover({ item }: { item: ExploreItem }) {
  if (!item.deepLink)
    return (
      <div className="space-y-4">
        <p className="max-w-xl text-white/70">
          {item.hasAudio
            ? "This one can't be opened from a link yet: find it in EXPLORE in the game."
            : "Chart only: play along to the song in your own music app. Opening chart-only uploads from a link isn't supported yet; download the chart below."}
        </p>
        <Button href="/download" variant="ghost">
          Get Riffover
        </Button>
      </div>
    );
  return (
    <div>
      <div className="flex flex-wrap items-center gap-3">
        <Button href={item.deepLink} size="lg">
          Open in Riffover
        </Button>
        <Button href="/download" variant="ghost" size="lg">
          Get Riffover
        </Button>
      </div>
      <p className="mt-4 max-w-xl text-sm text-white/55">
        The game opens the song and asks before it downloads anything ({formatSize(item.totalSize)}). Don&apos;t have Riffover?{" "}
        <Link href="/download" className="text-amber underline underline-offset-4 hover:decoration-2">
          Download it
        </Link>
        : {priceClause()}, on Windows for now. Nothing happened? Start Riffover once after installing, then press the button again; your browser may ask before it opens the
        app.
      </p>
    </div>
  );
}

/** The top of a listing page: big cover on the left; eyebrow, title, artist, stat row, keep badge and the open button on the right. */
export function ListingHero({ item }: { item: ExploreItem }) {
  const length = formatLength(item.durationSec);
  const stats = [
    ...(item.bpm ? [{ value: item.bpm, label: "BPM" }] : []),
    ...(length ? [{ value: length, label: "Length" }] : []),
    { value: formatSize(item.totalSize), label: "Download" },
    { value: item.license.name, label: "License" },
    ...(item.rating ? [ratingStat(item.rating)] : []),
  ];
  return (
    <header className="grid gap-8 md:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] md:gap-12 lg:gap-16">
      <div className="cut-xl relative self-start overflow-hidden">
        <Cover item={item} priority />
        <KindTag kind={item.kind} className="absolute top-0 left-0 h-7 px-3 text-[11px]" />
      </div>
      <div className="min-w-0 md:pt-2">
        <p className="eyebrow text-amber">
          {item.kind === "song" ? "Free song" : "Chart"} <span className="text-white/60">·</span> {sourceLabel(item.source)}
        </p>
        <h1 className="mt-3 font-display text-5xl leading-[0.92] break-words sm:text-7xl">{item.title}</h1>
        <p className="mt-3 text-xl font-semibold text-white/60">{item.artist || "Unknown artist"}</p>
        <StatRow stats={stats} className="mt-8 border-y border-white/10 py-4" />
        <p className="mt-5 text-sm text-white/65">
          <span className="eyebrow mr-2 text-[10px] text-white/60">{kindCopy[item.kind].label}</span>
          {kindCopy[item.kind].long}
        </p>
        {freeToKeep(item.license.id) && <KeepBadge license={item.license} className="mt-5" />}
        <div className="mt-8">
          <OpenInRiffover item={item} />
        </div>
      </div>
    </header>
  );
}

function Section({ eyebrow, title, children, aside }: { eyebrow: string; title: string; children: ReactNode; aside?: ReactNode }) {
  return (
    <section className="mt-16 sm:mt-20">
      <div className="flex flex-wrap items-end justify-between gap-4 border-b border-white/10 pb-3">
        <div>
          <p className="eyebrow text-[11px] text-amber">{eyebrow}</p>
          <h2 className="mt-1 font-display text-3xl uppercase sm:text-4xl">{title}</h2>
        </div>
        {aside}
      </div>
      <div className="mt-6">{children}</div>
    </section>
  );
}

/** A details row, like the game's song card: tracked label, plain value. */
function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-1 border-b border-white/[0.08] py-3 sm:grid-cols-[11rem_1fr] sm:gap-6">
      <dt className="eyebrow pt-0.5 text-[10px] text-white/60">{label}</dt>
      <dd className="min-w-0 text-white/90">{children}</dd>
    </div>
  );
}

const linkClass = "underline decoration-white/30 underline-offset-4 hover:text-amber hover:decoration-amber";

/** Who made it, the license, the credit line (with a copy button), and where it comes from. */
export function Credits({ item }: { item: ExploreItem }) {
  const keep = freeToKeep(item.license.id);
  return (
    <Section eyebrow="Credits" title="Who made it" aside={item.credit ? <CopyButton text={item.credit} label="Copy credit" /> : undefined}>
      {item.credit && (
        <blockquote className="border-l-2 border-amber pl-4 text-lg font-semibold whitespace-pre-line text-amber">{item.credit}</blockquote>
      )}
      <dl className="mt-6">
        <Row label="Artist">{item.artist || "Unknown"}</Row>
        <Row label="License">
          {item.license.url ? (
            <a href={item.license.url} rel="license noopener" className={linkClass}>
              {item.license.name}
            </a>
          ) : (
            item.license.name
          )}
          {keep && (
            <span className="mt-1 block text-sm text-white/55">
              {keep === "pd"
                ? "Public domain: download it, keep it, share it."
                : `You can download these files, keep them and share them, as long as you follow the license${
                    /-sa-/i.test(item.license.id) ? " (credit the artist and share alike)" : /-by-/i.test(item.license.id) ? " (credit the artist)" : ""
                  }. Keep the credit line with them.`}
            </span>
          )}
        </Row>
        {item.album && <Row label="Album">{item.album}</Row>}
        <Row label="Chart">{chartLine(item)}</Row>
        {item.published && (
          <Row label="Version">
            Version {item.published.version}, updated {new Date(item.published.updatedAt).toLocaleDateString("en-US", { month: "short", day: "numeric", year: "numeric", timeZone: "UTC" })}
            <span className="mt-1 block text-sm text-white/55">
              Published from Riffover&apos;s STUDIO. When {item.charter ?? "its charter"} publishes a newer version it replaces this one, and players who have it see UPDATE AVAILABLE in the game.
            </span>
          </Row>
        )}
        {item.format && (
          <Row label="Format">
            {formatLabel[item.format]}
            {item.contents && (
              <span className="mt-1 block text-sm text-white/55">
                {item.contents.format === "sng" || item.contents.format === "zip" ? `${item.contents.chart === "mid" ? "notes.mid" : "notes.chart"}${item.contents.ini ? ", song.ini" : ""}. ` : item.contents.ini ? "With song.ini. " : ""}
                {contentsLine(item.contents)}
              </span>
            )}
          </Row>
        )}
        {item.charter && item.chartOrigin !== "generated" && !/pack$/i.test(item.charter) && <Row label="Charter">{item.charter}</Row>}
        {item.sourceText && <Row label="Source">{item.sourceText}</Row>}
        {item.sourceUrl && (
          <Row label="Source link">
            <a href={item.sourceUrl} rel={item.source === "community" ? "noopener nofollow ugc" : "noopener"} className={`${linkClass} break-all`}>
              {item.sourceUrl}
            </a>
          </Row>
        )}
        {item.sharedBy && <Row label="Shared by">{item.sharedBy}</Row>}
        <Row label="Listed in">
          {item.source === "official" ? "The Riffover catalog: openly licensed songs picked and checked by the Riffover team" : "Community uploads, reviewed before listing"}
        </Row>
      </dl>
    </Section>
  );
}

/** The difficulty table. */
export function Difficulties({ item }: { item: ExploreItem }) {
  return (
    <Section eyebrow="The chart" title="Difficulties">
      <DifficultyTable item={item} />
    </Section>
  );
}

/** What a download holds, with sizes, checksums and a link to each file. */
export function FileTable({ item, links = true }: { item: ExploreItem; links?: boolean }) {
  return (
    <Section eyebrow="What you download" title="Files" aside={<span className="font-mono text-[12px] tracking-[0.14em] text-white/55 uppercase">{formatSize(item.totalSize)} total</span>}>
      <p className="mb-4 max-w-2xl text-sm text-white/55">The game checks every file&apos;s size and sha256 checksum before it installs the song.</p>
      <ul className="border-t border-white/10">
        {item.files.map((f) => (
          <li key={f.role} className="grid grid-cols-[1fr_auto] items-baseline gap-x-6 gap-y-1 border-b border-white/[0.08] py-3 sm:grid-cols-[14rem_1fr_auto]">
            <span className="font-semibold text-white">
              {links && f.url ? (
                <a href={f.url} className="hover:text-amber" rel="nofollow">
                  {f.label}
                </a>
              ) : (
                f.label
              )}
            </span>
            <span className="order-last col-span-2 truncate font-mono text-[11px] text-white/60 sm:order-none sm:col-span-1" title={f.sha256 ? `sha256 ${f.sha256}` : undefined}>
              {f.sha256 ? `sha256 ${f.sha256.slice(0, 24)}…` : ""}
            </span>
            <span className="text-right font-mono text-[12px] tracking-[0.1em] text-white/65 uppercase">{formatSize(f.size)}</span>
          </li>
        ))}
      </ul>
    </Section>
  );
}
