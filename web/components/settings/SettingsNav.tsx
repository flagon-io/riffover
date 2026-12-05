"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { activeSection, SETTINGS_GROUPS } from "./nav";

/**
 * The settings sidebar. Wide screens get grouped links with the current page on the amber band; narrow ones
 * a labelled section picker that navigates when it changes.
 */
export default function SettingsNav() {
  const pathname = usePathname();
  const router = useRouter();
  const active = activeSection(pathname);
  return (
    <>
      <div className="md:hidden">
        <label htmlFor="settings-section" className="eyebrow block text-[11px] text-white/60">
          Section
        </label>
        <select
          id="settings-section"
          value={active?.href ?? ""}
          onChange={(e) => router.push(e.target.value)}
          className="cut-sm mt-2 block h-12 w-full border border-white/15 bg-black/40 px-3 text-base text-white focus:border-amber focus:outline-none"
        >
          {!active && <option value="">Choose a section</option>}
          {SETTINGS_GROUPS.map((g) => (
            <optgroup key={g.label} label={g.label}>
              {g.items.map((i) => (
                <option key={i.href} value={i.href}>
                  {i.label}
                </option>
              ))}
            </optgroup>
          ))}
        </select>
      </div>
      <nav aria-label="Settings" className="hidden md:block">
        {SETTINGS_GROUPS.map((g) => (
          <div key={g.label} className="border-t border-white/10 pt-4 pb-5 first:border-t-0 first:pt-0">
            <p className="eyebrow px-3 text-[10px] text-white/60">{g.label}</p>
            <ul className="mt-2">
              {g.items.map((i) => (
                <li key={i.href}>
                  <Link
                    href={i.href}
                    aria-current={active?.href === i.href ? "page" : undefined}
                    className="cut block px-3 py-2 text-sm font-semibold text-white/70 transition-colors hover:bg-white/5 hover:text-white focus-visible:outline-2 focus-visible:outline-offset-[-2px] focus-visible:outline-amber aria-[current=page]:cut-chip aria-[current=page]:bg-amber aria-[current=page]:text-ink"
                  >
                    {i.label}
                  </Link>
                </li>
              ))}
            </ul>
          </div>
        ))}
      </nav>
    </>
  );
}
