"use client";

import { useId, useState, useSyncExternalStore } from "react";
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
 * The amount picker for supporting Riffover: a slider, one-tap amounts and a field for any amount up to
 * `support.max`, starting on the suggestion. The field takes what's typed as it is and only clamps when it loses
 * focus, so typing a big amount over the suggestion isn't fought keystroke by keystroke. The download is free and separate, so this only picks a tip. `notice`: show
 * why checkout sent you back (off where the page shows it elsewhere).
 */
export default function SupportAmount({ amount, onChange, notice = true }: { amount: number; onChange: (dollars: number) => void; notice?: boolean }) {
  const id = useId();
  const clamp = (n: number) => (Number.isFinite(n) ? Math.min(support.max, Math.max(support.minPaid, Math.round(n))) : support.minPaid);
  const picks = support.picks.filter((p) => p >= support.minPaid);
  // What's in the field while it's being typed in; null shows the amount itself.
  const [typing, setTyping] = useState<string | null>(null);
  const set = (n: number) => {
    setTyping(null);
    onChange(n);
  };

  return (
    <fieldset className="text-left">
      <legend className="eyebrow block w-full text-[11px] text-white/60">Pick an amount, or type your own</legend>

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
          onChange={(e) => set(clamp(e.target.valueAsNumber))}
          className="h-2 w-full cursor-pointer accent-amber"
        />
        <label htmlFor={`${id}-custom`} className="sr-only">
          Your amount in US dollars, up to {formatDollars(support.max)}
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
            value={typing ?? amount}
            onChange={(e) => {
              setTyping(e.target.value);
              const n = e.target.valueAsNumber;
              if (Number.isInteger(n) && n >= support.minPaid && n <= support.max) onChange(n);
            }}
            onBlur={() => {
              if (typing === null) return;
              const n = Number.parseFloat(typing);
              set(Number.isFinite(n) ? clamp(n) : amount); // emptied: back to the amount it was
            }}
            className="h-full w-20 bg-transparent px-1.5 font-mono text-lg text-white outline-none [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
          />
        </span>
      </div>

      <div className="mt-3 flex gap-2" role="group" aria-label="Quick amounts">
        {picks.map((p) => (
          <button
            key={p}
            type="button"
            aria-pressed={amount === p}
            onClick={() => set(p)}
            className={`btn btn-sm min-w-16 ${amount === p ? "btn-primary" : "btn-secondary"}`}
          >
            {formatDollars(p)}
            {p === support.suggested && <span className="sr-only"> (suggested)</span>}
          </button>
        ))}
      </div>
      <p className="mt-2 text-xs text-white/60">
        {formatDollars(support.suggested)} suggested, or type any whole-dollar amount up to {formatDollars(support.max)} in the box. US dollars.
      </p>

      {notice && <SupportNotice className="mt-4" />}
    </fieldset>
  );
}
