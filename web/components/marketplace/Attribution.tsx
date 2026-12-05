import { fileRoles, formatBytes } from "@/lib/marketplace/package";
import type { Listing } from "@/lib/server/submissions";

/** Everything a listing has to credit: who made the music and the chart, the license, the credit line, the source. */
export function Attribution({ l }: { l: Listing }) {
  return (
    <dl className="grid gap-x-6 gap-y-4 text-sm sm:grid-cols-[10rem_1fr]">
      <dt className="font-bold uppercase tracking-[0.12em] text-white/50">Artist</dt>
      <dd className="text-white">{l.artist}</dd>
      <dt className="font-bold uppercase tracking-[0.12em] text-white/50">Chart by</dt>
      <dd className="text-white">{l.chartAuthor}</dd>
      <dt className="font-bold uppercase tracking-[0.12em] text-white/50">License</dt>
      <dd className="text-white">
        {l.license.url ? (
          <a href={l.license.url} rel="noopener" className="underline underline-offset-4 hover:text-amber">
            {l.license.name}
          </a>
        ) : (
          l.license.name
        )}
      </dd>
      <dt className="font-bold uppercase tracking-[0.12em] text-white/50">Credit</dt>
      <dd className="whitespace-pre-line text-white/85">{l.credit}</dd>
      {l.sourceUrl && (
        <>
          <dt className="font-bold uppercase tracking-[0.12em] text-white/50">Source link</dt>
          <dd className="min-w-0">
            <a href={l.sourceUrl} rel="noopener nofollow ugc" className="break-all underline underline-offset-4 hover:text-amber">
              {l.sourceUrl}
            </a>
          </dd>
        </>
      )}
      <dt className="font-bold uppercase tracking-[0.12em] text-white/50">Shared by</dt>
      <dd className="text-white">{l.uploader}</dd>
    </dl>
  );
}

export function FileList({ l }: { l: Listing }) {
  return (
    <ul className="divide-y divide-white/10 rounded-xl border border-white/10">
      {l.files.map((f) => (
        <li key={f.role} className="flex flex-col gap-1 px-4 py-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0">
            <a href={`/marketplace/${l.id}/files/${f.role}`} className="font-bold text-white hover:text-amber">
              {fileRoles[f.role].label}
            </a>
            <span className="ml-2 text-sm text-white/50">{formatBytes(f.size)}</span>
          </div>
          {f.sha256 && <code className="truncate font-mono text-[11px] text-white/40" title={`sha256 ${f.sha256}`}>sha256 {f.sha256.slice(0, 16)}…</code>}
        </li>
      ))}
    </ul>
  );
}

export function formatDuration(sec: number | null) {
  if (!sec) return null;
  return `${Math.floor(sec / 60)}:${String(Math.floor(sec % 60)).padStart(2, "0")}`;
}
