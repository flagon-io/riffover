/** Number and date formatting for scores, in one place so every page reads the same. */

export const formatScore = (n: number) => n.toLocaleString("en-US");

/** 0.9571 → "95.7%". */
export const formatAccuracy = (a: number | null) => (a === null ? "—" : `${(Math.floor(a * 1000) / 10).toFixed(1)}%`);

export const formatDate = (d: Date) => d.toLocaleDateString("en-US", { year: "numeric", month: "short", day: "numeric", timeZone: "UTC" });

export const formatMonth = (d: Date) => d.toLocaleDateString("en-US", { year: "numeric", month: "long", timeZone: "UTC" });

/** 5400000 → "1h 30m"; under an hour "42m". */
export function formatPlayTime(ms: number) {
  const minutes = Math.round(ms / 60000);
  if (minutes < 60) return `${minutes}m`;
  return `${Math.floor(minutes / 60).toLocaleString("en-US")}h ${minutes % 60}m`;
}

/** 12345678 → "12.3M", for big totals in tight stat tiles. */
export function compact(n: number) {
  return new Intl.NumberFormat("en-US", { notation: "compact", maximumFractionDigits: 1 }).format(n);
}

export const DEVICE_LABEL: Record<string, string> = { guitar: "Guitar", drums: "Drums", gamepad: "Gamepad", keyboard: "Keyboard", mixed: "Mixed" };
