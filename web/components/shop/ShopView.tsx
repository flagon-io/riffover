import Link from "next/link";
import type { ReactNode } from "react";
import ProductArt from "@/components/shop/ProductArt";
import { PageHero, Stacked } from "@/components/PageHero";
import {
    type Category,
    categories,
    disclosure,
    type Product,
    products,
    type Setup,
} from "@/lib/shop";
import { site } from "@/lib/site";

const heroTexts: { id: string; title: string; lede: string }[] = [
    {
        id: "all",
        title: "Shop",
        lede: "Riffover plays fine on a keyboard, but it was made for a guitar. Start with one of these, look over drum kits and mics, add what you need, and look out for Riffover merch.",
    },
    ...categories.map((c) => ({ id: c.id, title: c.title, lede: c.lede })),
];

/** The shop, all of it (`category` unset) or one category; each is its own page so filters are real links. */
export default function ShopView({ category }: { category?: Category }) {
    const current = categories.find((c) => c.id === category);
    const shown = category ? [category] : categories.map((c) => c.id);
    const featured = products.find((p) => p.featured);

    return (
        <>
            {/* Every page's heading and lede sit stacked, only the current one visible, so the hero is always as tall as
                the tallest of them at any width and switching tabs never moves the page. */}
            <PageHero
                glow="stage"
                eyebrow={current ? "Shop" : "Gear & merch"}
                title={<Stacked current={current?.id ?? "all"} items={heroTexts.map((t) => ({ id: t.id, node: t.title }))} />}
                lede={<Stacked current={current?.id ?? "all"} items={heroTexts.map((t) => ({ id: t.id, node: t.lede }))} />}
            />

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
                            <ul className="grid gap-x-6 gap-y-10 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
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
            <ArtLink
                href={main?.href}
                className="relative block aspect-4/3 overflow-hidden cut-xl bg-night transition-transform duration-300 group-hover:-translate-y-1"
            >
                <Spec p={p} />
            </ArtLink>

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
                {p.instrument && (
                    <p className="mt-2.5 text-xs">
                        <TestedNote tested={p.variants.some((v) => v.tested)} />
                    </p>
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

/**
 * The drawing opens the listing, as in any store. It's a second way to the same link as the name and the
 * button, so it's kept out of the tab order and away from screen readers. Merch that isn't for sale has none.
 */
function ArtLink({
    href,
    className,
    children,
}: {
    href?: string;
    className: string;
    children: ReactNode;
}) {
    if (!href) {
        return <div className={className}>{children}</div>;
    }

    return (
        <a
            href={href}
            target="_blank"
            rel="sponsored noopener"
            tabIndex={-1}
            aria-hidden="true"
            className={className}
        >
            {children}
        </a>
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
            <TestedNote tested={tested} />
        </p>
    );
}

function TestedNote({ tested }: { tested: boolean }) {
    return tested ? (
        <span className="font-bold text-neutral-700">✓ Tested with Riffover</span>
    ) : (
        <span className="text-neutral-600">Not tested with Riffover yet</span>
    );
}

/**
 * The card's picture: our own low-poly drawing of the product, with its maker, model and edition set over
 * it like a gear label. The product sits as in a store photo, body low on the right; a scrim from the
 * bottom left keeps the text readable.
 */
function Spec({ p, large = false }: { p: Product; large?: boolean }) {
    const model =
        p.maker && p.name.startsWith(p.maker)
            ? p.name.slice(p.maker.length).trim()
            : p.name;
    const badge = p.badge ?? (p.soon ? "Coming soon" : undefined);
    return (
        <div className="absolute inset-0 overflow-hidden bg-night text-white">
            <ProductArt p={p} lift={large} className="absolute inset-0 size-full" />
            <div
                aria-hidden="true"
                className="absolute inset-0 bg-linear-to-tr from-ink via-ink/70 via-30% to-transparent to-60%"
            />
            <div className={`relative flex h-full flex-col justify-end p-6 ${large ? "sm:p-8" : "sm:p-8 xl:p-6"}`}>
                <div className="text-shadow-lg text-shadow-ink">
                    {p.maker && (
                        <p className="mb-2 text-xs font-bold uppercase tracking-[0.22em] text-white/75">
                            {p.maker}
                        </p>
                    )}
                    <p
                        className={`font-display uppercase leading-[0.95] text-balance ${large ? "text-5xl sm:text-7xl" : "text-4xl sm:text-5xl lg:text-4xl xl:text-3xl"}`}
                    >
                        {model}
                    </p>
                    {!p.soon && (
                        <p className="mt-2 text-sm font-bold uppercase tracking-[0.14em] text-amber">
                            {p.edition}
                        </p>
                    )}
                    {badge && (
                        <div className="mt-3 flex">
                            <Badge className="text-shadow-none">{badge}</Badge>
                        </div>
                    )}
                </div>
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
                        <ArtLink href={p.variants[0]?.href} className="absolute inset-0 block">
                            <Spec p={p} large />
                        </ArtLink>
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
