"use client";

import { type ReactNode, useState, useSyncExternalStore } from "react";
import PayWhatYouWant from "@/components/sections/PayWhatYouWant";
import { formatDollars, support } from "@/lib/support";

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
  "btn w-full gap-2 px-4 sm:w-auto sm:min-w-52 sm:px-6";

/** An OS toggle that starts on yours, and what you can get for the one selected. */
export default function DownloadPicker({
  systems,
  icons,
  aside,
  headingLevel: Title = "h3",
  pay = false,
}: {
  systems: OsInfo[];
  icons: Record<Os, ReactNode>;
  aside?: ReactNode;
  headingLevel?: "h2" | "h3";
  /** Paying is switched on (a Stripe key is set): show the price picker. Off, every download is a plain link. */
  pay?: boolean;
}) {
  // The server can't know your OS: it renders Windows, and the client swaps in its guess on hydration.
  const detected = useSyncExternalStore(noop, detect, () => null);
  const [chosen, setChosen] = useState<Os | null>(null);
  const os = chosen ?? detected ?? "windows";
  const current = systems.find((s) => s.id === os) ?? systems[0];
  const [amount, setAmount] = useState<number>(support.suggested);
  // Only offer a price when there's something to download right now.
  const priced = pay && current.supported && current.options.some((o) => o.primary && o.href);

  return (
    <div className="mx-auto max-w-3xl overflow-hidden cut-xl border border-white/12 bg-panel/70">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-white/10 px-4 py-3">
        <div role="tablist" aria-label="Operating system" className="cut flex w-full bg-black/40 p-1 sm:w-auto">
          {systems.map((s) => {
            const on = s.id === os;
            return (
              <button
                key={s.id}
                type="button"
                role="tab"
                aria-selected={on}
                onClick={() => setChosen(s.id)}
                className={`flex flex-1 items-center justify-center gap-1.5 cut-sm px-2 py-2 text-[13px] font-semibold transition-colors sm:flex-none sm:gap-2 sm:px-3.5 sm:py-1.5 sm:text-sm ${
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
        <p className="mx-auto mt-2 max-w-md text-sm text-white/60">{current.note}</p>
        {priced && <PayWhatYouWant amount={amount} onChange={setAmount} />}
        <div className="mt-7 flex flex-wrap justify-center gap-3">
          {current.supported ? (
            current.options.map((o) =>
              priced && o.primary && amount > 0 ? (
                // A plain form, so paying works without JavaScript too. Stripe's page takes the card; the
                // thank-you page has the download.
                <form key={o.label} method="post" action="/download/checkout" className="w-full sm:w-auto">
                  <input type="hidden" name="amount" value={amount} />
                  <button type="submit" className={`${button} btn-primary`}>
                    Pay {formatDollars(amount)} and download
                  </button>
                </form>
              ) : o.href ? (
                <a
                  key={o.label}
                  href={o.href}
                  rel="noopener"
                  className={`${button} ${o.primary ? "btn-primary" : "btn-secondary"}`}
                >
                  {o.label}
                </a>
              ) : (
                <span
                  key={o.label}
                  className={`${button} ${o.primary ? "bg-amber/10 text-amber" : "bg-white/5 text-white/50"}`}
                >
                  {o.primary && <span className="size-1.5 animate-pulse rounded-full bg-amber" />}
                  {o.soon}
                </span>
              ),
            )
          ) : (
            <span className={`${button} bg-white/5 text-white/55`}>Planned</span>
          )}
        </div>
        {current.supported && current.callout}
      </div>
    </div>
  );
}
