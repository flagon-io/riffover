"use client";

import { type ReactNode, useState, useSyncExternalStore } from "react";

export type Os = "windows" | "macos" | "linux";

export type DownloadOption = {
  label: string;
  /** A live link; null shows `soon` in its place. */
  href: string | null;
  soon: string;
  primary?: boolean;
};

export type OsInfo = {
  id: Os;
  name: string;
  /** False shows it as planned: selectable, with nothing to download. */
  supported: boolean;
  /** One line under the OS name: versions, or what's planned. */
  note: string;
  options: DownloadOption[];
  /** Shown under the buttons, e.g. what a development build is. */
  callout?: ReactNode;
};

/** Best guess at the visitor's OS. Anything unrecognized (phones included) lands on Windows. */
function detect(): Os {
  const ua = navigator.userAgent;
  if (/Mac OS X|Macintosh/.test(ua) && !/iPhone|iPad/.test(ua)) return "macos";
  if (/Linux|X11/.test(ua) && !/Android/.test(ua)) return "linux";
  return "windows";
}

const noop = () => () => {};

// Phones: full-width buttons with slightly tighter type, so "Pre-alpha installer · 61 MB" stays on one line at 360px.
const button =
  "inline-flex h-12 w-full items-center justify-center gap-2 rounded-md px-4 text-[13px] font-bold uppercase tracking-[0.05em] sm:w-auto sm:min-w-52 sm:px-6 sm:text-sm sm:tracking-[0.08em]";

/** An OS toggle that starts on yours, and what you can get for the one selected. */
export default function DownloadPicker({
  systems,
  icons,
  aside,
  headingLevel: Title = "h3",
}: {
  systems: OsInfo[];
  icons: Record<Os, ReactNode>;
  aside?: ReactNode;
  headingLevel?: "h2" | "h3";
}) {
  // The server can't know your OS: it renders Windows, and the client swaps in its guess on hydration.
  const detected = useSyncExternalStore(noop, detect, () => null);
  const [chosen, setChosen] = useState<Os | null>(null);
  const os = chosen ?? detected ?? "windows";
  const current = systems.find((s) => s.id === os) ?? systems[0];

  return (
    <div className="mx-auto max-w-3xl overflow-hidden rounded-2xl border border-white/12 bg-panel/70 shadow-[0_30px_80px_-30px_rgba(0,0,0,0.8)]">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 px-4 py-3">
        <div role="tablist" aria-label="Operating system" className="flex w-full rounded-full bg-black/40 p-1 sm:w-auto">
          {systems.map((s) => {
            const on = s.id === os;
            return (
              <button
                key={s.id}
                type="button"
                role="tab"
                aria-selected={on}
                onClick={() => setChosen(s.id)}
                className={`flex flex-1 items-center justify-center gap-1.5 rounded-full px-2 py-2 text-[13px] font-semibold transition-colors sm:flex-none sm:gap-2 sm:px-3.5 sm:py-1.5 sm:text-sm ${
                  on ? "bg-white text-black" : s.supported ? "text-white/75 hover:text-white" : "text-white/60 hover:text-white/80"
                }`}
              >
                <span className="hidden sm:inline [&>svg]:size-4">{icons[s.id]}</span>
                {s.name}
                {!s.supported && <span className={`text-[9px] font-bold uppercase tracking-[0.14em] ${on ? "text-black/50" : "text-white/55"}`}>Soon</span>}
              </button>
            );
          })}
        </div>
        {aside}
      </div>

      <div role="tabpanel" className="px-5 py-10 text-center sm:px-10">
        <Title className="text-3xl font-bold tracking-tight">Riffover for {current.name}</Title>
        <p className="mx-auto mt-2 max-w-md text-sm text-white/55">{current.note}</p>
        <div className="mt-7 flex flex-wrap justify-center gap-3">
          {current.supported ? (
            current.options.map((o) =>
              o.href ? (
                <a
                  key={o.label}
                  href={o.href}
                  rel="noopener"
                  className={`${button} transition-all hover:-translate-y-0.5 ${
                    o.primary ? "bg-amber text-black hover:bg-amber-hot" : "border border-white/25 hover:border-white/60 hover:bg-white/5"
                  }`}
                >
                  {o.label}
                </a>
              ) : (
                <span
                  key={o.label}
                  className={`${button} ${o.primary ? "border border-amber/60 bg-amber/10 text-amber" : "border border-white/15 text-white/50"}`}
                >
                  {o.primary && <span className="size-1.5 animate-pulse rounded-full bg-amber" />}
                  {o.soon}
                </span>
              ),
            )
          ) : (
            <span className={`${button} border border-white/10 text-white/55`}>Planned</span>
          )}
        </div>
        {current.supported && current.callout}
      </div>
    </div>
  );
}
