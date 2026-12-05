import Link from "next/link";
import type { ReactNode } from "react";
import { Eyebrow, GemRow } from "@/components/ui";
import Wordmark from "@/components/Wordmark";
import {
    type Category,
    categories,
    disclosure,
    type Product,
    products,
    type Setup,
} from "@/lib/shop";
import { laneColors, site } from "@/lib/site";

/** The shop, all of it (`category` unset) or one category; each is its own page so filters are real links. */
export default function ShopView({ category }: { category?: Category }) {
    const current = categories.find((c) => c.id === category);
    const shown = category ? [category] : categories.map((c) => c.id);
    const featured = products.find((p) => p.featured);

    return (
        <>
            <section className="relative overflow-hidden bg-night pt-20 pb-10 sm:pt-28">
                <div className="relative mx-auto max-w-7xl px-5 sm:px-8">
                    <Eyebrow className="text-amber">
                        {current ? "Shop" : "Gear & merch"}
                    </Eyebrow>
                    <h1 className="mt-4 font-display text-6xl uppercase leading-[0.95] sm:text-8xl">
                        {current?.title ?? "Shop"}
                    </h1>
                    <p className="mt-5 max-w-2xl text-lg text-white/70">
                        {current?.lede ??
                            "Riffover plays fine on a keyboard, but it was made for a guitar. Start with one of these, add what you need, and look out for Riffover merch."}
                    </p>
                </div>
            </section>

            <Filters active={category} />

            <div className="bg-paper text-neutral-950">
                {(!category || category === "guitars") && featured && (
                    <Featured p={featured} />
                )}
                {(!category || category === "guitars") && <Guide />}
                {shown.map((id) => {
                    const cat = categories.find((c) => c.id === id)!;
                    // The featured product has its own section above, on the pages that show it.
                    const items = sorted(
                        products.filter(
                            (p) =>
                                p.category === id &&
                                !(
                                    p.featured &&
                                    (!category || category === "guitars")
                                ),
                        ),
                    );
                    return (
                        <section
                            key={id}
                            className="mx-auto max-w-7xl px-5 py-14 sm:px-8 sm:py-16"
                            aria-labelledby={`shop-${id}`}
                        >
                            {!category && (
                                <div className="mb-8 flex items-end justify-between gap-6 border-b border-neutral-300 pb-4">
                                    <h2
                                        id={`shop-${id}`}
                                        className="text-3xl font-bold uppercase tracking-tight sm:text-4xl"
                                    >
                                        {cat.title}
                                    </h2>
                                    <Link
                                        href={cat.href}
                                        className="text-sm font-bold uppercase tracking-[0.12em] text-neutral-600 hover:text-neutral-950"
                                    >
                                        See all →
                                    </Link>
                                </div>
                            )}
                            {category && (
                                <h2 id={`shop-${id}`} className="sr-only">
                                    {cat.title}
                                </h2>
                            )}
                            <ul className="grid gap-x-6 gap-y-10 sm:grid-cols-2 lg:grid-cols-3">
                                {items.map((p) => (
                                    <li key={p.id}>
                                        <ProductCard p={p} />
                                    </li>
                                ))}
                            </ul>
                        </section>
                    );
                })}
                <p className="mx-auto max-w-7xl px-5 pb-16 text-sm text-neutral-600 sm:px-8">
                    {disclosure} See each listing for photos and the current
                    price. Tried one of these with Riffover?{" "}
                    <a
                        href={`${site.repo}/issues`}
                        rel="noopener"
                        className="underline underline-offset-4 hover:text-neutral-950"
                    >
                        Tell us how it went
                    </a>
                    .
                </p>
            </div>
        </>
    );
}

/** Easiest setup first, then the rest in catalog order. */
function sorted(items: Product[]) {
    return [...items].sort(
        (a, b) => Number(b.setup === "default") - Number(a.setup === "default"),
    );
}

function Filters({ active }: { active?: Category }) {
    const tabs = [
        { id: undefined, label: "All", href: "/shop" },
        ...categories,
    ];
    return (
        <nav
            aria-label="Shop categories"
            className="sticky top-16 z-40 border-y border-white/10 bg-ink/90 backdrop-blur-md"
        >
            <ul className="mx-auto flex max-w-7xl gap-2 overflow-x-auto px-5 py-3 scrollbar-none sm:px-8 [&::-webkit-scrollbar]:hidden">
                {tabs.map((t) => {
                    const count = t.id
                        ? products.filter((p) => p.category === t.id).length
                        : products.length;
                    const on = t.id === active;
                    return (
                        <li key={t.href} className="shrink-0">
                            <Link
                                href={t.href}
                                aria-current={on ? "page" : undefined}
                                className={`inline-flex h-9 items-center gap-2 cut-sm px-4 text-xs font-bold uppercase tracking-[0.12em] transition-colors ${
                                    on
                                        ? "bg-amber text-black"
                                        : "border border-white/20 text-white/75 hover:border-white/50 hover:text-white"
                                }`}
                            >
                                {t.label}
                                <span
                                    className={
                                        on ? "text-black/70" : "text-white/60"
                                    }
                                >
                                    {count}
                                </span>
                            </Link>
                        </li>
                    );
                })}
            </ul>
        </nav>
    );
}

/** Which guitar: the one decision that matters, in three lines. */
function Guide() {
    const points: [Setup | null, string, ReactNode][] = [
        [
            "default",
            "Easiest: Xbox & PC editions",
            "Xbox 360 guitars and Xbox One/Series guitars (through their dongle) work with no setup. On Xbox One/Series guitars Riffover reads tilt and the whammy too.",
        ],
        [
            "bind",
            "Any other guitar: bind once",
            "PlayStation, multi-platform and PC guitars that show up as a game controller get mapped in a few seconds with the binding wizard.",
        ],
        [
            null,
            "Wireless means its dongle",
            "Most wireless guitars connect to a PC through the USB dongle in the box. An old wireless Xbox 360 guitar needs a 360 receiver.",
        ],
    ];
    return (
        <section
            className="mx-auto max-w-7xl px-5 pt-12 sm:px-8 sm:pt-14"
            aria-labelledby="guide-title"
        >
            <h2
                id="guide-title"
                className="text-xs font-bold uppercase tracking-[0.22em] text-neutral-600"
            >
                Which guitar?
            </h2>
            <ul className="mt-4 grid gap-4 md:grid-cols-3">
                {points.map(([setup, title, body]) => (
                    <li
                        key={title}
                        className="flex flex-col cut-xl bg-white p-6 ring-1 ring-neutral-200"
                    >
                        <p className="font-bold uppercase tracking-tight">
                            {title}
                        </p>
                        <p className="mt-2 text-sm leading-relaxed text-neutral-600">
                            {body}
                        </p>
                        {setup && (
                            <div className="mt-auto pt-4">
                                <SetupChip setup={setup} />
                            </div>
                        )}
                    </li>
                ))}
            </ul>
        </section>
    );
}

function ProductCard({ p }: { p: Product }) {
    const main = p.variants[0];
    return (
        <article className="group flex h-full flex-col">
            <div className="relative grid aspect-4/3 place-items-center overflow-hidden cut-xl bg-[#ececef] ring-1 ring-neutral-200 transition-transform duration-300 group-hover:-translate-y-1">
                <Art p={p} />
                {p.soon && (
                    <span className="absolute top-4 left-4 cut-xs bg-amber px-3 py-1 text-[11px] font-bold uppercase tracking-[0.12em] text-black">
                        Coming soon
                    </span>
                )}
            </div>

            <div className="mt-5 flex flex-1 flex-col">
                <p className="text-xs font-bold uppercase tracking-[0.16em] text-neutral-600">
                    {p.edition}
                </p>
                <h3 className="mt-1.5 text-xl font-bold uppercase tracking-tight">
                    {main ? (
                        <a
                            href={main.href}
                            target="_blank"
                            rel="sponsored noopener"
                            className="hover:underline hover:underline-offset-4"
                        >
                            {p.name}
                        </a>
                    ) : (
                        p.name
                    )}
                </h3>
                {p.setup && (
                    <SetupPill
                        setup={p.setup}
                        tested={p.variants.some(
                            (v) => v.tested && (v.setup ?? p.setup) === p.setup,
                        )}
                    />
                )}
                <p className="mt-3 text-sm leading-relaxed text-neutral-600">
                    {p.blurb}
                </p>

                {p.variants.length > 1 && (
                    <div className="mt-4 flex flex-wrap gap-2">
                        {p.variants.map((v) => (
                            <a
                                key={v.href}
                                href={v.href}
                                target="_blank"
                                rel="sponsored noopener"
                                className="inline-flex h-8 items-center gap-2 cut-xs border border-neutral-300 px-3 text-xs font-bold text-neutral-700 hover:border-neutral-950"
                            >
                                <span
                                    className="size-3 rounded-full ring-1 ring-black/20"
                                    style={{ background: v.body }}
                                />
                                {v.label}
                            </a>
                        ))}
                    </div>
                )}

                <div className="mt-auto pt-5">
                    {main ? (
                        <a
                            href={main.href}
                            target="_blank"
                            rel="sponsored noopener"
                            className="btn btn-dark h-11 w-full gap-2"
                        >
                            Check price on Amazon{" "}
                            <span aria-hidden="true">↗</span>
                        </a>
                    ) : (
                        <span className="inline-flex h-11 w-full items-center justify-center cut border border-neutral-300 text-xs font-bold uppercase tracking-[0.08em] text-neutral-600">
                            Not for sale yet
                        </span>
                    )}
                </div>
            </div>
        </article>
    );
}

function SetupChip({ setup }: { setup: Setup }) {
    const s =
        setup === "default"
            ? {
                  c: "#157a41",
                  bg: "#e3f6ea",
                  label: "Default layout · no setup expected",
              }
            : { c: "#7a5300", bg: "#fdf1d3", label: "Bind once in Riffover" };
    return (
        <span
            className="inline-flex items-center gap-1.5 cut-xs px-2.5 py-1 text-xs font-bold"
            style={{ color: s.c, background: s.bg }}
        >
            <span
                className="size-1.5 rounded-full"
                style={{ background: s.c }}
            />
            {s.label}
        </span>
    );
}

function SetupPill({
    setup,
    tested = false,
}: {
    setup: Setup;
    tested?: boolean;
}) {
    return (
        <p className="mt-2.5 flex flex-wrap items-center gap-x-2 gap-y-1 text-xs">
            <SetupChip setup={setup} />
            {tested ? (
                <span className="font-bold text-neutral-700">
                    ✓ Tested with Riffover
                </span>
            ) : (
                <span className="text-neutral-600">
                    Not tested with Riffover yet
                </span>
            )}
        </p>
    );
}

function Art({ p }: { p: Product }) {
    if (p.category === "merch")
        return p.id === "logo-tee" ? <Tee /> : <Stickers />;
    return <Spec p={p} />;
}

/**
 * A spec card in place of a product photo: maker, model, edition and finishes, set like a gear label.
 * It never pretends to be a picture of the product (we can't use the store's photos).
 */
function Spec({ p, large = false }: { p: Product; large?: boolean }) {
    const model =
        p.maker && p.name.startsWith(p.maker)
            ? p.name.slice(p.maker.length).trim()
            : p.name;
    const tint =
        p.category === "guitars"
            ? laneColors[(p.id.length * 3) % laneColors.length]
            : "#8b5cf6";
    return (
        <div
            className="absolute inset-0 flex flex-col justify-between bg-neutral-950 p-6 text-white sm:p-8"
            style={{
                backgroundImage: `radial-gradient(90% 70% at 85% 0%, ${tint}33, transparent 60%), radial-gradient(80% 60% at 0% 100%, #8b5cf622, transparent 60%)`,
            }}
        >
            <div className="flex items-start justify-between gap-4">
                <span className="text-xs font-bold uppercase tracking-[0.22em] text-white/55">
                    {p.maker ?? ""}
                </span>
                <span className="font-mono text-[10px] uppercase tracking-[0.18em] text-white/60">
                    {p.category === "guitars" ? "5-fret" : p.category}
                </span>
            </div>
            <div>
                <p
                    className={`font-display uppercase leading-[0.95] text-balance ${large ? "text-6xl sm:text-8xl" : "text-5xl"}`}
                >
                    {model}
                </p>
                <p className="mt-3 text-sm font-bold uppercase tracking-[0.14em] text-amber">
                    {p.edition}
                </p>
            </div>
            {/* Keeps the model name in the same place whether or not there's a badge. */}
            <div className="flex h-6 items-end">
                {p.badge && <Badge>{p.badge}</Badge>}
            </div>
        </div>
    );
}

function Badge({
    children,
    className = "",
}: {
    children: ReactNode;
    className?: string;
}) {
    return (
        <span
            className={`cut-xs bg-amber px-3 py-1 text-[11px] font-bold uppercase tracking-[0.12em] text-black ${className}`}
        >
            {children}
        </span>
    );
}

/** The lead product, big: what it is, each edition with its setup, and the way to buy it. */
function Featured({ p }: { p: Product }) {
    return (
        <section
            className="mx-auto max-w-7xl px-5 pt-14 sm:px-8 sm:pt-16"
            aria-labelledby="featured-title"
        >
            <div className="grid overflow-hidden cut-xl bg-white ring-1 ring-neutral-200 lg:grid-cols-[1.15fr_1fr]">
                <div className="relative aspect-4/3 lg:aspect-auto lg:min-h-120">
                    {p.photo ? (
                        <>
                            {/* eslint-disable-next-line @next/next/no-img-element -- our own photo from public/, sized by the frame */}
                            <img
                                src={p.photo}
                                alt={p.name}
                                className="absolute inset-0 size-full object-cover"
                            />
                            {p.badge && (
                                <Badge className="absolute bottom-6 left-6 sm:bottom-8 sm:left-8">
                                    {p.badge}
                                </Badge>
                            )}
                        </>
                    ) : (
                        <Spec p={p} large />
                    )}
                </div>
                <div className="flex flex-col p-7 sm:p-10">
                    <p className="text-xs font-bold uppercase tracking-[0.22em] text-neutral-600">
                        Featured guitar
                    </p>
                    <h2
                        id="featured-title"
                        className="mt-3 font-display text-5xl uppercase leading-[0.95] sm:text-6xl"
                    >
                        {p.name}
                    </h2>
                    <p className="mt-4 leading-relaxed text-neutral-600">
                        {p.blurb}
                    </p>
                    <ul className="mt-7 space-y-3">
                        {p.variants.map((v) => (
                            <li
                                key={v.href}
                                className="flex flex-col gap-3 cut-lg border border-neutral-200 p-4 sm:flex-row sm:items-center sm:justify-between"
                            >
                                <div>
                                    <p className="font-bold uppercase tracking-tight">
                                        {v.label} edition
                                    </p>
                                    {(v.setup ?? p.setup) && (
                                        <SetupPill
                                            setup={(v.setup ?? p.setup)!}
                                            tested={v.tested}
                                        />
                                    )}
                                </div>
                                <a
                                    href={v.href}
                                    target="_blank"
                                    rel="sponsored noopener"
                                    className="btn btn-dark h-11 shrink-0 gap-2"
                                >
                                    Check price{" "}
                                    <span aria-hidden="true">↗</span>
                                </a>
                            </li>
                        ))}
                    </ul>
                </div>
            </div>
        </section>
    );
}

/** The tee's print, shown as a print preview: we don't have a photo of a real shirt yet. */
function Tee() {
    return (
        <div
            className="absolute inset-0 flex flex-col justify-between bg-neutral-950 p-6 text-white sm:p-8"
            style={{
                backgroundImage:
                    "radial-gradient(60% 50% at 50% 50%, #ffb22e22, transparent 70%)",
            }}
        >
            <div className="flex items-start justify-end">
                <span className="font-mono text-[10px] uppercase tracking-[0.18em] text-white/60">
                    Front print
                </span>
            </div>
            <Wordmark className="mx-auto h-auto w-[78%]" />
            <p className="text-center text-xs font-bold uppercase tracking-[0.22em] text-white/55">
                Black tee
            </p>
        </div>
    );
}

function Stickers() {
    return (
        <div className="relative grid h-[70%] w-[78%] place-items-center">
            <div className="absolute top-[12%] left-[6%] -rotate-6 cut-lg bg-neutral-950 px-6 py-5 shadow-xl ring-4 ring-white">
                <Wordmark detail="flat" className="h-10 w-auto" />
            </div>
            <div className="absolute right-[6%] bottom-[10%] grid size-28 rotate-6 place-items-center rounded-full bg-neutral-950 shadow-xl ring-4 ring-white">
                <GemRow size={12} />
            </div>
        </div>
    );
}
