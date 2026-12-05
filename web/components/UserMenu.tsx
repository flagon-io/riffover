"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { type KeyboardEvent, useEffect, useId, useRef, useState } from "react";
import Avatar from "@/components/settings/Avatar";
import { authClient } from "@/lib/auth-client";
import NavAvatar from "./NavAvatar";

type SessionUser = { username?: string | null; displayUsername?: string | null; image?: string | null };

/** The signed-in player as the header shows them, or null. */
export function useAccount() {
  const { data, isPending } = authClient.useSession();
  const user = data?.user as SessionUser | undefined;
  const username = user?.username ?? null;
  return {
    isPending,
    account: data
      ? { username, name: user?.displayUsername || username || "Player", image: user?.image ?? null, profile: username ? `/u/${username}` : "/settings/profile" }
      : null,
  };
}

/** The pages that are yours: the account menu's items, in order. */
export function accountLinks(profile: string) {
  return [
    { href: profile, label: "Your profile" },
    { href: "/settings/scores", label: "Your scores" },
    { href: "/settings/uploads", label: "Your uploads" },
    { href: "/settings/friends", label: "Your friends" },
    { href: "/settings", label: "Settings" },
  ];
}

/** Signs out with Better Auth, then lands on home with the server's view of the session refreshed. */
export function useSignOut() {
  const router = useRouter();
  return async () => {
    await authClient.signOut();
    router.push("/");
    router.refresh();
  };
}

const iconButton = "size-9 place-items-center cut-sm text-white/80 transition-colors hover:bg-white/10 hover:text-white";
const itemClass =
  "band-row flex h-10 w-full items-center px-3 text-left text-sm font-semibold text-white/80 outline-none [--band-bleed:0px] [--band-cut:8px]";

/**
 * The account slot in the top bar (wide screens; phones get the same items in the menu sheet). While the
 * session loads it holds a skeleton of the button's size; signed out it's the person icon linking to
 * /settings (which asks you to sign in); signed in, your avatar opens a menu: who you are, your pages, sign out.
 * Menu-button pattern: arrows, Home/End, Esc returns to the button, Tab or a click outside closes it.
 */
export default function UserMenu() {
  const pathname = usePathname();
  const { isPending, account } = useAccount();
  const signOut = useSignOut();
  const [openOn, setOpenOn] = useState<string | null>(null);
  const open = openOn === pathname; // following a link closes the menu
  const [focusOnOpen, setFocusOnOpen] = useState<"first" | "last">("first");
  const root = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const menu = useRef<HTMLDivElement>(null);
  const id = useId();

  const items = () => Array.from(menu.current?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? []);
  const close = (refocus: boolean) => {
    setOpenOn(null);
    if (refocus) button.current?.focus();
  };

  useEffect(() => {
    if (!open) return;
    const list = Array.from(menu.current?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? []);
    (focusOnOpen === "last" ? list.at(-1) : list[0])?.focus();
    const onDown = (e: PointerEvent) => {
      if (!root.current?.contains(e.target as Node)) setOpenOn(null);
    };
    document.addEventListener("pointerdown", onDown);
    return () => document.removeEventListener("pointerdown", onDown);
  }, [open, focusOnOpen]);

  if (isPending) return <span aria-hidden="true" className="skeleton hidden size-9 cut-sm sm:block" />;

  if (!account)
    return (
      <Link href="/settings" aria-label="Your account settings" aria-current={pathname.startsWith("/settings") ? "page" : undefined} className={`hidden ${iconButton} aria-[current=page]:text-amber sm:grid`}>
        <NavAvatar />
      </Link>
    );

  const openMenu = (at: "first" | "last") => {
    setFocusOnOpen(at);
    setOpenOn(pathname);
  };

  const onButtonKey = (e: KeyboardEvent) => {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      openMenu(e.key === "ArrowUp" ? "last" : "first");
    }
  };

  // The pointer and the keyboard share one highlight: hovering an item focuses it.
  const hover = (e: { currentTarget: HTMLElement }) => {
    if (document.activeElement !== e.currentTarget) e.currentTarget.focus();
  };

  const onMenuKey = (e: KeyboardEvent) => {
    const list = items();
    const at = list.indexOf(document.activeElement as HTMLElement);
    const go = (i: number) => {
      e.preventDefault();
      list[(i + list.length) % list.length]?.focus();
    };
    if (e.key === "ArrowDown") go(at + 1);
    else if (e.key === "ArrowUp") go(at < 0 ? -1 : at - 1);
    else if (e.key === "Home") go(0);
    else if (e.key === "End") go(-1);
    else if (e.key === "Escape") {
      e.preventDefault();
      close(true);
    } else if (e.key === "Tab") close(false);
  };

  return (
    <div ref={root} className="relative hidden sm:block">
      <button
        ref={button}
        type="button"
        aria-label="Your account"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? `${id}-menu` : undefined}
        onClick={() => (open ? close(false) : openMenu("first"))}
        onKeyDown={onButtonKey}
        className={`grid ${iconButton} aria-expanded:bg-white/10 aria-expanded:text-white`}
      >
        <Avatar url={account.image} name={account.name} size={24} />
      </button>

      {open && (
        <div
          ref={menu}
          id={`${id}-menu`}
          role="menu"
          aria-label="Your account"
          onKeyDown={onMenuKey}
          className="cut-lg absolute top-full right-0 z-50 mt-2 w-64 border border-white/10 bg-panel py-2 shadow-[0_18px_40px_-12px_rgb(0_0_0/0.8)] motion-safe:transition-[opacity,translate] motion-safe:duration-150 motion-safe:ease-out motion-safe:starting:-translate-y-1 motion-safe:starting:opacity-0"
        >
          <div className="flex items-center gap-3 border-b border-white/10 px-4 pt-2 pb-4">
            <Avatar url={account.image} name={account.name} size={40} />
            <div className="min-w-0">
              <p className="truncate font-semibold text-white">{account.name}</p>
              {account.username && <p className="truncate font-mono text-xs tracking-[0.06em] text-white/60">@{account.username}</p>}
            </div>
          </div>
          <div className="px-2 pt-2">
            {accountLinks(account.profile).map((l) => (
              <Link key={l.href} href={l.href} role="menuitem" tabIndex={-1} onClick={() => setOpenOn(null)} onPointerMove={hover} className={itemClass}>
                {l.label}
              </Link>
            ))}
          </div>
          <div role="separator" className="my-2 border-t border-white/10" />
          <div className="px-2">
            <button
              type="button"
              role="menuitem"
              tabIndex={-1}
              onPointerMove={hover}
              onClick={async () => {
                setOpenOn(null);
                await signOut();
              }}
              className={itemClass}
            >
              Sign out
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
