"use client";

import { useId, useSyncExternalStore } from "react";
import { formatDollars, support } from "@/lib/support";

/** Why the checkout route sent you back (?pay=…), in words. */
const NOTICES: Record<string, string> = {
  unavailable: "Paying isn't switched on yet. The download is free in the meantime.",
  error: "Checkout couldn't start just now. Try again in a minute, or download free.",
  busy: "That's a lot of tries. Give it a few minutes, or download free.",
  amount: `Pick a whole-dollar amount from $${support.minPaid} to $${support.max}, or $0 to download free.`,
};

const noop = () => () => {};
const readNotice = () => NOTICES[new URLSearchParams(window.location.search).get("pay") ?? ""] ?? null;

/**
 * The price picker: a slider from $0 up, one-tap amounts and a number field for anything else. The
 * suggestion is where it starts; $0 is a real choice, not a hidden one.
 */
export default function PayWhatYouWant({ amount, onChange }: { amount: number; onChange: (dollars: number) => void }) {
  const id = useId();
  const notice = useSyncExternalStore(noop, readNotice, () => null);
  const clamp = (n: number) => (Number.isFinite(n) ? Math.min(support.max, Math.max(0, Math.round(n))) : 0);

  return (
    <fieldset className="mx-auto mt-7 max-w-md text-left">
      <legend className="eyebrow block w-full text-center text-[11px] text-white/60">Pay what you want</legend>
      <p className="mt-2 text-center text-sm leading-relaxed text-white/60">
        Riffover is open source, so it&apos;s the same game at any price. Paying supports its development, and $0 is fine too.
      </p>

      <div className="mt-5 flex items-center gap-4">
        <label htmlFor={`${id}-slider`} className="sr-only">
          Price in US dollars
        </label>
        <input
          id={`${id}-slider`}
          type="range"
          min={0}
          max={support.sliderMax}
          step={1}
          value={Math.min(amount, support.sliderMax)}
          aria-valuetext={amount === 0 ? "Free" : `${formatDollars(amount)}`}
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
            min={0}
            max={support.max}
            step={1}
            value={amount}
            onChange={(e) => onChange(clamp(e.target.valueAsNumber))}
            className="h-full w-16 bg-transparent px-1.5 font-mono text-lg text-white outline-none [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
          />
        </span>
      </div>

      <div className="mt-3 flex justify-center gap-2" role="group" aria-label="Quick amounts">
        {support.picks.map((p) => (
          <button
            key={p}
            type="button"
            aria-pressed={amount === p}
            onClick={() => onChange(p)}
            className={`btn btn-sm min-w-16 ${amount === p ? "btn-primary" : "btn-secondary"}`}
          >
            {p === 0 ? "Free" : formatDollars(p)}
            {p === support.suggested && <span className="sr-only"> (suggested)</span>}
          </button>
        ))}
      </div>
      <p className="mt-2 text-center text-xs text-white/60">
        {formatDollars(support.suggested)} suggested. Prices in US dollars.
      </p>

      {notice && (
        <p role="status" className="cut-sm mt-4 border border-amber/40 bg-amber/10 px-3 py-2 text-center text-sm text-white">
          {notice}
        </p>
      )}
    </fieldset>
  );
}
