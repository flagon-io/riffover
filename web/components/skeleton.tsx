import type { CSSProperties, ReactNode } from "react";
import { cn } from "@/lib/utils";

/**
 * Skeletons: what a page shows where its data will be, shaped exactly like that data, so nothing moves
 * when it arrives. Square blocks with a calm pulse (styles in globals.css, still under reduced motion).
 *
 * - `Loading` wraps a skeleton: aria-busy, and "Loading…" for screen readers. The blocks inside are hidden from
 *   them; `className` lays the blocks out (it goes on their direct parent, so space-y and flex work).
 * - `SkeletonBlock` is a box with the real thing's size: a cover (aspect-square), an input (h-12), a button.
 * - `SkeletonLine` is a line of unknown text: give it the real text's classes (font, size, leading) and a width.
 * - `SkeletonText` is known text (a label, a hint) laid out for real but drawn as bars, so it wraps the same.
 *
 * Use them in a Suspense fallback (or loading.tsx), mirroring the markup of what loads: same wrappers, same
 * margins, same grid. Anything that only appears after hydration needs its space reserved the same way.
 */

export function Loading({ label = "Loading…", className, children, as: Tag = "div" }: { label?: string; className?: string; children: ReactNode; as?: "div" | "section" | "article" }) {
  return (
    <Tag aria-busy="true">
      <span role="status" className="sr-only">
        {label}
      </span>
      <div aria-hidden="true" className={className}>
        {children}
      </div>
    </Tag>
  );
}

export function SkeletonBlock({ className, style }: { className?: string; style?: CSSProperties }) {
  return <div className={cn("skeleton", className)} style={style} />;
}

/** One line of text not known yet. `className` carries the real text's type classes; `width` is the bar's (default 60%). */
export function SkeletonLine({ className, width = "60%" }: { className?: string; width?: string }) {
  return (
    <span className={cn("skeleton-line block", className)}>
      <span style={{ width }}>{" "}</span>
    </span>
  );
}

/** Known text drawn as bars: same wrapping and height as the real thing. Inline; put it in the real element. */
export function SkeletonText({ children, className }: { children: ReactNode; className?: string }) {
  return <span className={cn("skeleton-text", className)}>{children}</span>;
}

/** A button with known text, at its real size: the text sets the width, drawn as one block. `className` carries the button's size and type classes. */
export function SkeletonButton({ children, className }: { children: ReactNode; className?: string }) {
  return (
    <span className={cn("skeleton inline-flex h-12 items-center justify-center px-6 text-sm font-bold whitespace-nowrap text-transparent uppercase tracking-[0.06em] select-none", className)}>
      {children}
    </span>
  );
}

/** A form field (components/forms.tsx Field) before the form is ready: its label, the input box and its hint, at their real sizes. */
export function SkeletonField({ label, hint, className }: { label: string; hint?: ReactNode; className?: string }) {
  return (
    <div className={cn("space-y-2", className)}>
      <span className="block text-xs font-bold uppercase tracking-[0.14em]">
        <SkeletonText>{label}</SkeletonText>
      </span>
      <SkeletonBlock className="cut-sm h-12 w-full" />
      {hint && (
        <p className="text-sm leading-relaxed">
          <SkeletonText>{hint}</SkeletonText>
        </p>
      )}
    </div>
  );
}
