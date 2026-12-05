"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import Avatar from "@/components/settings/Avatar";
import { navPages, pages, site } from "@/lib/site";
import { Button } from "./ui";
import UserMenu, { accountLinks, useAccount, useSignOut } from "./UserMenu";
import Wordmark from "./Wordmark";

const mobileRow =
  "band-row -mx-3 flex h-14 items-center justify-between border-b border-white/10 px-3 text-sm font-bold uppercase tracking-[0.12em] text-white/80 [--band-bleed:0px] [--band-cut:8px]";

export default function Nav() {
  const pathname = usePathname();
  const { account } = useAccount();
  const signOut = useSignOut();
  const [scrolled, setScrolled] = useState(false);
  const [openOn, setOpenOn] = useState<string | null>(null);
  const open = openOn === pathname; // following a link closes the menu
  // Only the home page has a hero for the bar to float over; everywhere else it starts solid.
  const solid = scrolled || open || pathname !== "/";

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 40);
    onScroll();
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  // Next scrolls a new page to the top of its own element, which sits below the banner and this bar.
  // A link to another page should land at the very top instead; back/forward keep their restored position.
  const popped = useRef(false);
  useEffect(() => {
    const onPop = () => (popped.current = true);
    window.addEventListener("popstate", onPop);
    return () => window.removeEventListener("popstate", onPop);
  }, []);
  const lastPath = useRef(pathname);
  useEffect(() => {
    if (lastPath.current === pathname) return;
    lastPath.current = pathname;
    if (popped.current) popped.current = false;
    else if (!window.location.hash) window.scrollTo({ top: 0, behavior: "instant" });
  }, [pathname]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpenOn(null);
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open]);

  return (
    <header
      className={`sticky top-0 z-50 transition-colors duration-300 ${
        solid ? "border-b border-white/10 bg-ink/95 md:bg-ink/90 md:backdrop-blur-md" : "border-b border-transparent bg-transparent"
      }`}
    >
      <div className="mx-auto flex h-16 max-w-7xl items-center justify-between gap-3 px-5 sm:gap-6 sm:px-8">
        <div className="flex items-center gap-10">
          <Link href="/" className="shrink-0" aria-label="Riffover home">
            <Wordmark detail="flat" className="h-7 w-auto" />
          </Link>
          <nav aria-label="Main" className="hidden items-center gap-7 md:flex">
            {navPages.map((p) => (
              <Link
                key={p.href}
                href={p.href}
                aria-current={pathname === p.href || pathname.startsWith(`${p.href}/`) ? "page" : undefined}
                className="relative py-2 text-xs font-bold uppercase tracking-[0.12em] text-white/75 transition-colors hover:text-white aria-[current=page]:text-white after:absolute after:inset-x-0 after:-bottom-0.5 after:h-0.5 after:origin-left after:scale-x-0 after:bg-amber after:transition-transform aria-[current=page]:after:scale-x-100"
              >
                {p.label}
              </Link>
            ))}
          </nav>
        </div>
        <div className="flex items-center gap-2 sm:gap-3">
          <a
            href={site.repo}
            rel="noopener"
            aria-label="Riffover on GitHub"
            className="hidden size-9 place-items-center cut-sm text-white/80 transition-colors hover:bg-white/10 hover:text-white sm:grid"
          >
            <svg viewBox="0 0 16 16" width="18" height="18" fill="currentColor" aria-hidden="true">
              <path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.013 8.013 0 0016 8c0-4.42-3.58-8-8-8z" />
            </svg>
          </a>
          <UserMenu />
          <Button href="/download" size="sm" aria-current={pathname === "/download" ? "page" : undefined}>
            Download
          </Button>
          <button
            type="button"
            aria-label={open ? "Close menu" : "Open menu"}
            aria-expanded={open}
            aria-controls="mobile-menu"
            onClick={() => setOpenOn(open ? null : pathname)}
            className="grid size-10 place-items-center cut-sm text-white transition-colors hover:bg-white/10 md:hidden"
          >
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" aria-hidden="true">
              {open ? <path d="M6 6l12 12M18 6 6 18" /> : <path d="M4 7h16M4 12h16M4 17h16" />}
            </svg>
          </button>
        </div>
      </div>

      {open && (
        <nav id="mobile-menu" aria-label="Main" className="max-h-[calc(100dvh-4rem)] overflow-y-auto overscroll-contain border-t border-white/10 bg-ink md:hidden">
          <ul className="mx-auto max-w-7xl px-5 py-3">
            {pages.map((p) => (
              <li key={p.href}>
                <Link
                  href={p.href}
                  aria-current={pathname === p.href || pathname.startsWith(`${p.href}/`) ? "page" : undefined}
                  onClick={() => setOpenOn(null)}
                  data-selected={pathname === p.href || pathname.startsWith(`${p.href}/`)}
                  className="band-row -mx-3 flex h-14 items-center justify-between border-b border-white/10 px-3 text-sm font-bold uppercase tracking-[0.12em] text-white/80 [--band-bleed:0px] [--band-cut:8px]"
                >
                  {p.label}
                  <span aria-hidden="true" className="opacity-60">→</span>
                </Link>
              </li>
            ))}
            {account ? (
              <>
                <li className="-mx-3 flex items-center gap-3 border-b border-white/10 px-3 py-4">
                  <Avatar url={account.image} name={account.name} size={40} />
                  <div className="min-w-0">
                    <p className="truncate font-semibold text-white">{account.name}</p>
                    {account.username && <p className="truncate font-mono text-xs tracking-[0.06em] text-white/60">@{account.username}</p>}
                  </div>
                </li>
                {accountLinks(account.profile).map((l) => (
                  <li key={l.href}>
                    <Link href={l.href} onClick={() => setOpenOn(null)} className={mobileRow}>
                      {l.label}
                      <span aria-hidden="true" className="opacity-60">→</span>
                    </Link>
                  </li>
                ))}
                <li>
                  <button
                    type="button"
                    onClick={async () => {
                      setOpenOn(null);
                      await signOut();
                    }}
                    className={`${mobileRow} w-[calc(100%+1.5rem)] text-left`}
                  >
                    Sign out
                  </button>
                </li>
              </>
            ) : (
              <li>
                <Link href="/settings" onClick={() => setOpenOn(null)} className={mobileRow}>
                  Account
                  <span aria-hidden="true" className="opacity-60">→</span>
                </Link>
              </li>
            )}
            <li>
              <a href={site.repo} rel="noopener" className="band-row -mx-3 flex h-14 items-center justify-between px-3 text-sm font-bold uppercase tracking-[0.12em] text-white/80 [--band-bleed:0px] [--band-cut:8px]">
                GitHub
                <span aria-hidden="true" className="opacity-60">↗</span>
              </a>
            </li>
          </ul>
        </nav>
      )}
    </header>
  );
}
