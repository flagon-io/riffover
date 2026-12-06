"use client";

import { useId, useSyncExternalStore } from "react";
import { formatDollars, support } from "@/lib/support";

/** Why the checkout route sent you back (?support=…), in words. */
const NOTICES: Record<string, string> = {
  unavailable: "Support isn't switched on yet. The download is free either way.",
  error: "Checkout couldn't start just now. Try again in a minute. The download is free either way.",
  busy: "That's a lot of tries. Give it a few minutes. The download is free either way.",
  amount: `Pick a whole-dollar amount from $${support.minPaid} to $${support.max}.`,
};

const noop = () => () => {};
const readNotice = () => NOTICES[new URLSearchParams(window.location.search).get("support") ?? ""] ?? null;

/** Why checkout sent you back, if it did: the download page shows it beside the button you pressed. */
export function SupportNotice({ className = "" }: { className?: string }) {
  const notice = useSyncExternalStore(noop, readNotice, () => null);
  if (!notice) return null;
  return (
    <p role="status" className={`cut-sm border border-amber/40 bg-amber/10 px-3 py-2 text-sm text-white ${className}`}>
      {notice}
    </p>
  );
}

/**
 * The amount picker for supporting Riffover: a slider, one-tap amounts and a number field for anything
 * else, starting on the suggestion. The download is free and separate, so this only picks a tip. `notice`: show
 * why checkout sent you back (off where the page shows it elsewhere).
 */
export default function SupportAmount({ amount, onChange, notice = true }: { amount: number; onChange: (dollars: number) => void; notice?: boolean }) {
  const id = useId();
  const clamp = (n: number) => (Number.isFinite(n) ? Math.min(support.max, Math.max(support.minPaid, Math.round(n))) : support.minPaid);
  const picks = support.picks.filter((p) => p >= support.minPaid);

  return (
    <fieldset className="text-left">
      <legend className="eyebrow block w-full text-[11px] text-white/60">Pick an amount</legend>

      <div className="mt-4 flex items-center gap-4">
        <label htmlFor={`${id}-slider`} className="sr-only">
          Amount in US dollars
        </label>
        <input
          id={`${id}-slider`}
          type="range"
          min={support.minPaid}
          max={support.sliderMax}
          step={1}
          value={Math.min(amount, support.sliderMax)}
          aria-valuetext={formatDollars(amount)}
          onChange={(e) => onChange(clamp(e.target.valueAsNumber))}
          className="h-2 w-full cursor-pointer accent-amber"
        />
        <label htmlFor={`${id}-custom`} className="sr-only">
          Custom amount in US dollars
        </label>
        <span className="cut-sm flex h-11 shrink-0 items-center border border-white/20 bg-black/40 pl-3 focus-within:border-amber">
          <span className="font-mono text-white/60" aria-hidden="true">
            $
          </span>
          <input
            id={`${id}-custom`}
            type="number"
            inputMode="numeric"
            min={support.minPaid}
            max={support.max}
            step={1}
            value={amount}
            onChange={(e) => onChange(clamp(e.target.valueAsNumber))}
            className="h-full w-16 bg-transparent px-1.5 font-mono text-lg text-white outline-none [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
          />
        </span>
      </div>

      <div className="mt-3 flex gap-2" role="group" aria-label="Quick amounts">
        {picks.map((p) => (
          <button
            key={p}
            type="button"
            aria-pressed={amount === p}
            onClick={() => onChange(p)}
            className={`btn btn-sm min-w-16 ${amount === p ? "btn-primary" : "btn-secondary"}`}
          >
            {formatDollars(p)}
            {p === support.suggested && <span className="sr-only"> (suggested)</span>}
          </button>
        ))}
      </div>
      <p className="mt-2 text-xs text-white/60">
        {formatDollars(support.suggested)} suggested. Amounts in US dollars.
      </p>

      {notice && <SupportNotice className="mt-4" />}
    </fieldset>
  );
}
