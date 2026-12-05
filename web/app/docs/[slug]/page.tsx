import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Suspense } from "react";
import { Loading, SkeletonBlock, SkeletonLine } from "@/components/skeleton";
import DocEnhancer from "@/components/docs/DocEnhancer";
import DocKeys from "@/components/docs/DocKeys";
import DocToc from "@/components/docs/DocToc";
import { repoBlob } from "@/lib/docs";
import { JsonLd, breadcrumbs, techArticle } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { getDoc, getDocs } from "../data";

export const ensureStatic = "navigation";

export async function generateStaticParams() {
  return (await getDocs()).map((d) => ({ slug: d.slug }));
}

export async function generateMetadata({ params }: { params: Promise<{ slug: string }> }): Promise<Metadata> {
  const { slug } = await params;
  const doc = (await getDocs()).find((d) => d.slug === slug);
  if (!doc) return {};
  return pageMetadata({ path: `/docs/${doc.slug}`, title: `${doc.title} · Docs`, description: doc.description, image: `/docs/${doc.slug}/card` });
}

/** The doc reads its slug inside Suspense, so every link to /docs/… shares one App Shell (Partial Prefetching). */
export default function DocPage({ params }: { params: Promise<{ slug: string }> }) {
  return (
    <Suspense fallback={<DocFallback />}>
      <Doc params={params} />
    </Suspense>
  );
}

/** The doc's header while it loads, at its real line heights. Every doc is taller than a screen, so it holds a screen: the footer stays out of view. */
function DocFallback() {
  return (
    <Loading className="min-h-screen max-w-[46rem] py-10 sm:py-14" label="Loading the doc…">
      <div className="flex h-9 items-center justify-between gap-6">
        <SkeletonLine className="font-mono text-[11px] tracking-[0.24em]" width="6rem" />
        <SkeletonBlock className="h-9 w-[9.5rem]" />
      </div>
      <SkeletonLine className="mt-3 font-display text-4xl leading-[1.02] sm:text-5xl" width="75%" />
      <div className="mt-4 border-b border-white/10 pb-8 text-lg leading-relaxed">
        <SkeletonLine width="100%" />
        <SkeletonLine width="66%" />
      </div>
    </Loading>
  );
}

async function Doc({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const [doc, docs] = await Promise.all([getDoc(slug), getDocs()]);
  if (!doc) notFound();
  const i = docs.findIndex((d) => d.slug === doc.slug);
  const prev = docs[i - 1];
  const next = docs[i + 1];

  return (
    <div className="xl:grid xl:grid-cols-[minmax(0,1fr)_13rem] xl:gap-12">
      <article id="doc" tabIndex={-1} className="min-w-0 py-10 outline-none sm:py-14">
        <div className="max-w-[46rem]">
          <div className="flex items-center justify-between gap-6">
            <p className="font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">{doc.section}</p>
            <a href={`${repoBlob}/docs/${doc.file}`} rel="noopener" className="btn btn-secondary btn-sm shrink-0 gap-2">
              <svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d="M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z" />
              </svg>
              Edit on GitHub
            </a>
          </div>
          <h1 className="mt-3 font-display text-4xl uppercase leading-[1.02] text-balance text-white sm:text-5xl">{doc.heading}</h1>
          <p className="mt-4 border-b border-white/10 pb-8 text-lg leading-relaxed text-white/70">{doc.description}</p>

          {doc.toc.length > 1 && (
            <details className="border-b border-white/10 xl:hidden">
              <summary className="flex min-h-12 cursor-pointer items-center justify-between font-mono text-[11px] uppercase tracking-[0.24em] text-white/70 hover:text-white">
                On this page
                <span aria-hidden="true" className="faq-icon text-base text-amber transition-transform">+</span>
              </summary>
              <ul className="space-y-1 pb-5 text-sm">
                {doc.toc.map((t) => (
                  <li key={t.id} className={t.depth === 3 ? "pl-4" : ""}>
                    <a href={`#${t.id}`} className="block py-1 text-white/70 hover:text-amber">
                      {t.text}
                    </a>
                  </li>
                ))}
              </ul>
            </details>
          )}

          <div className="mt-8">
            <DocEnhancer html={doc.html} hasDiagrams={doc.hasDiagrams} />
          </div>

          {(prev || next) && (
            <nav aria-label="Previous and next" className="mt-14 grid border-y border-white/10 sm:grid-cols-2 sm:divide-x sm:divide-white/10">
              {prev ? (
                <Link href={`/docs/${prev.slug}`} rel="prev" className="group block py-5 sm:pr-6">
                  <span className="flex items-center gap-3 font-mono text-[11px] uppercase tracking-[0.24em] text-white/55">
                    <kbd className="docs-keycap" aria-hidden="true">←</kbd>
                    Previous
                  </span>
                  <span className="mt-2 block font-display text-2xl uppercase text-white group-hover:text-amber">{prev.title}</span>
                </Link>
              ) : (
                <span className="hidden sm:block" />
              )}
              {next && (
                <Link href={`/docs/${next.slug}`} rel="next" className="group block border-t border-white/10 py-5 text-right sm:border-t-0 sm:pl-6">
                  <span className="flex items-center justify-end gap-3 font-mono text-[11px] uppercase tracking-[0.24em] text-white/55">
                    Next
                    <kbd className="docs-keycap" aria-hidden="true">→</kbd>
                  </span>
                  <span className="mt-2 block font-display text-2xl uppercase text-white group-hover:text-amber">{next.title}</span>
                </Link>
              )}
              <DocKeys prev={prev ? `/docs/${prev.slug}` : null} next={next ? `/docs/${next.slug}` : null} />
            </nav>
          )}
        </div>
      </article>
      <aside className="hidden xl:block">
        <DocToc toc={doc.toc} />
      </aside>
      <JsonLd
        data={[
          techArticle({ path: `/docs/${doc.slug}`, headline: doc.heading, description: doc.description, section: doc.section, image: `/docs/${doc.slug}/card` }),
          breadcrumbs([
            { name: "Docs", path: "/docs" },
            { name: doc.title, path: `/docs/${doc.slug}` },
          ]),
        ]}
      />
    </div>
  );
}
