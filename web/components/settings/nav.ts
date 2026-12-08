/** The /settings sections, in sidebar order, under their group labels. */
export const SETTINGS_GROUPS = [
  { label: "Profile", items: [{ href: "/settings/profile", label: "Public profile" }] },
  {
    label: "Account",
    items: [
      { href: "/settings/account", label: "Account" },
      { href: "/settings/support", label: "Support and badges" },
    ],
  },
  {
    label: "Access",
    items: [
      { href: "/settings/security", label: "Password and two-factor" },
      { href: "/settings/devices", label: "Devices" },
      { href: "/settings/connections", label: "Connections" },
    ],
  },
  {
    label: "Riffover",
    items: [
      { href: "/settings/uploads", label: "Uploads" },
      { href: "/settings/songlists", label: "Songlists" },
      { href: "/settings/friends", label: "Friends" },
      { href: "/settings/sharing", label: "Sharing" },
      { href: "/settings/scores", label: "Scores" },
    ],
  },
] as const;

export const SETTINGS_PAGES = SETTINGS_GROUPS.flatMap((g) => g.items.map((i) => ({ ...i, group: g.label })));

/** The section a path is in (a deeper path counts as its section). */
export function activeSection(pathname: string) {
  return SETTINGS_PAGES.find((p) => pathname === p.href || pathname.startsWith(`${p.href}/`)) ?? null;
}
