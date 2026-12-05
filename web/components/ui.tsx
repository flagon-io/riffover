import Link from "next/link";
import type { ComponentProps, ReactNode } from "react";
import { laneColors } from "@/lib/site";

/** h1 when a section opens its own page, h2 when it's one section of the home page. */
export type HeadingLevel = "h1" | "h2";

/** The level for headings inside such a section, so a page never skips a level (h1 → h2, h2 → h3). */
export const subheading = (as: HeadingLevel) => (as === "h1" ? "h2" : "h3");

/**
 * Five lane-colored rings in a row: the brand's signature mark, like the fret rings at the bottom of
 * the highway (and the game's title screen). `size` is the outer diameter in px.
 */
export function GemRow({ className = "", size = 10 }: { className?: string; size?: number }) {
  return (
    <span className={`inline-flex items-center ${className}`} style={{ gap: size * 0.55 }} aria-hidden="true">
      {laneColors.map((c) => (
        <span
          key={c}
          className="block shrink-0 rounded-full"
          style={{
            width: size,
            height: size,
            border: `${Math.max(2, Math.round(size * 0.22))}px solid ${c}`,
            background: "rgb(8 5 14 / 0.6)",
            boxShadow: `0 0 ${size * 0.8}px -${size * 0.15}px ${c}, inset 0 0 ${size * 0.3}px color-mix(in srgb, ${c}, transparent 40%)`,
          }}
        />
      ))}
    </span>
  );
}

type ButtonProps = ComponentProps<"a"> & { variant?: "gold" | "ghost" | "dark"; size?: "sm" | "md" | "lg" };

export function Button({ variant = "gold", size = "md", className = "", children, ...props }: ButtonProps) {
  const sizes = {
    sm: "h-9 px-4 text-[11px]",
    md: "h-12 px-6 text-[13px]",
    lg: "h-14 px-8 text-sm",
  };
  const variants = {
    gold: "cut-chip bg-amber text-ink shadow-[0_10px_30px_-14px_rgb(255_178_46/0.8)] hover:bg-amber-hot",
    ghost: "border border-white/20 bg-white/[0.06] text-white hover:border-white/45 hover:bg-white/12",
    dark: "bg-black text-white hover:bg-neutral-800",
  };
  // Flat, tracked, in the cut shape, like the game's console buttons (PLAY, GENERATE CHART). The gold one
  // carries the chip: the main action on any page.
  const classes = `${size === "sm" ? "cut-sm" : "cut"} inline-flex items-center justify-center gap-2 font-mono font-semibold uppercase tracking-[0.2em] transition-colors duration-150 ${sizes[size]} ${variants[variant]} ${className}`;
  // Pages of this site go through <Link> for client-side navigation; anchors and other sites stay plain links.
  if (props.href?.startsWith("/")) {
    const { href, ...rest } = props;
    return (
      <Link href={href} className={classes} {...rest}>
        {children}
      </Link>
    );
  }
  return (
    <a className={classes} {...props}>
      {children}
    </a>
  );
}

export function Eyebrow({ children, className = "" }: { children: ReactNode; className?: string }) {
  return <p className={`text-xs font-bold uppercase tracking-[0.22em] ${className}`}>{children}</p>;
}

export function SectionHeading({
  eyebrow,
  title,
  tone = "dark",
  as: Heading = "h2",
  className = "",
}: {
  eyebrow: string;
  title: ReactNode;
  tone?: "dark" | "light";
  as?: HeadingLevel;
  className?: string;
}) {
  return (
    <div className={`reveal mx-auto max-w-3xl text-center ${className}`}>
      <Eyebrow className={tone === "dark" ? "text-amber" : "text-neutral-600"}>{eyebrow}</Eyebrow>
      <Heading
        className={`mt-4 text-4xl font-bold uppercase leading-[1.02] tracking-tight text-balance sm:text-5xl md:text-6xl ${tone === "dark" ? "text-white" : "text-neutral-950"}`}
      >
        {title}
      </Heading>
    </div>
  );
}
