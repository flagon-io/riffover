import type { ComponentProps, ReactNode } from "react";
import { Eyebrow } from "./ui";

/** Form pieces for the account and Discover pages, in the site's dark style. Inputs are 16px so phones don't zoom. */

export const inputClass =
  "block h-12 w-full rounded-md border border-white/15 bg-black/40 px-4 text-base text-white placeholder:text-white/35 transition-colors focus:border-amber focus:outline-none aria-[invalid=true]:border-lane-red";

/** A labelled field. `reminder` is a short standing note (shown even with errors), like the copyright reminders on the upload form. */
export function Field({
  label,
  hint,
  reminder,
  error,
  children,
  htmlFor,
}: {
  label: string;
  hint?: ReactNode;
  reminder?: ReactNode;
  error?: string | string[];
  children: ReactNode;
  htmlFor?: string;
}) {
  const errors = Array.isArray(error) ? error : error ? [error] : [];
  return (
    <div className="space-y-2">
      <label htmlFor={htmlFor} className="block text-xs font-bold uppercase tracking-[0.14em] text-white/70">
        {label}
      </label>
      {children}
      {hint && errors.length === 0 && <p className="text-sm leading-relaxed text-white/50">{hint}</p>}
      {reminder && <p className="border-l-2 border-amber/70 pl-3 text-sm leading-relaxed text-amber/90">{reminder}</p>}
      {errors.map((e) => (
        <p key={e} className="text-sm text-lane-red" role="alert">
          {e}
        </p>
      ))}
    </div>
  );
}

export function Input(props: ComponentProps<"input">) {
  return <input {...props} className={`${inputClass} ${props.className ?? ""}`} />;
}

const buttonBase =
  "inline-flex h-12 items-center justify-center gap-2 rounded-md px-6 text-sm font-bold uppercase tracking-[0.06em] transition-all duration-200 disabled:cursor-not-allowed disabled:opacity-50";

export function SubmitButton({ children, pending, variant = "gold", className = "", ...props }: ComponentProps<"button"> & { pending?: boolean; variant?: "gold" | "ghost" | "danger" }) {
  const variants = {
    gold: "bg-amber text-black hover:bg-amber-hot",
    ghost: "border border-white/25 text-white hover:border-white/60 hover:bg-white/5",
    danger: "border border-lane-red/60 text-lane-red hover:bg-lane-red/10",
  };
  return (
    <button type="submit" disabled={pending || props.disabled} {...props} className={`${buttonBase} ${variants[variant]} ${className}`}>
      {pending ? "Working…" : children}
    </button>
  );
}

export function Notice({ tone = "info", children }: { tone?: "info" | "error" | "success"; children: ReactNode }) {
  const tones = {
    info: "border-white/15 bg-white/5 text-white/80",
    error: "border-lane-red/40 bg-lane-red/10 text-white",
    success: "border-lane-green/40 bg-lane-green/10 text-white",
  };
  return (
    <div role={tone === "error" ? "alert" : "status"} className={`rounded-lg border px-4 py-3 text-sm leading-relaxed ${tones[tone]}`}>
      {children}
    </div>
  );
}

/** A page with one narrow card: sign-in, sign-up and friends. */
export function CardPage({ eyebrow, title, intro, children, wide = false }: { eyebrow: string; title: ReactNode; intro?: ReactNode; children: ReactNode; wide?: boolean }) {
  return (
    <section className="relative overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <div className="pointer-events-none absolute -top-40 left-1/2 h-80 w-[60rem] -translate-x-1/2 rounded-full bg-hot/15 blur-3xl" />
      <div className={`relative mx-auto ${wide ? "max-w-3xl" : "max-w-md"}`}>
        <Eyebrow className="text-amber">{eyebrow}</Eyebrow>
        <h1 className="mt-4 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">{title}</h1>
        {intro && <div className="mt-4 text-white/70">{intro}</div>}
        <div className="mt-8 rounded-2xl border border-white/10 bg-panel/70 p-5 sm:p-8">{children}</div>
      </div>
    </section>
  );
}

export function Spinner({ label = "Loading…" }: { label?: string }) {
  return <p className="animate-pulse text-sm text-white/50">{label}</p>;
}
