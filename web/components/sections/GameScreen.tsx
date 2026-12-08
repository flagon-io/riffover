import type { ReactNode } from "react";
import { lanes } from "@/lib/site";

/*
 * Small mocks of the game's own screens, for pages that show what the player will see (How it works, Features):
 * the game's menus, with Anton labels, an amber band on the selected row and tracked-caps badges. All decorative.
 */

/** A game screen's frame: eyebrow and title like the game's page headers, then its content. Decorative: hidden from screen readers. */
export function Screen({ eyebrow, title, children, footer }: { eyebrow: string; title: string; children: ReactNode; footer: string }) {
  return (
    <div aria-hidden="true" className="cut-xl overflow-hidden border border-white/10 bg-[radial-gradient(90%_80%_at_70%_0%,#22163a,#0b0812)] select-none">
      <div className="px-6 pt-6 sm:px-8 sm:pt-7">
        <p className="text-[10px] font-bold uppercase tracking-[0.24em] text-amber">{eyebrow}</p>
        <p className="mt-1 truncate font-display text-3xl uppercase leading-none text-white sm:text-4xl">{title}</p>
      </div>
      <div className="mt-5 border-t border-white/10 px-6 py-5 sm:px-8">{children}</div>
      <p className="border-t border-white/10 px-6 py-3 font-mono text-[10px] uppercase tracking-widest text-white/50 sm:px-8">{footer}</p>
    </div>
  );
}

/** A menu row as the game draws it: the selected one sits on the amber band. */
export function Row({ label, value, badge, on = false, dim = false }: { label: string; value?: string; badge?: string; on?: boolean; dim?: boolean }) {
  return (
    <div className={`-mx-3 flex items-center justify-between gap-3 cut-sm px-3 py-1.5 ${on ? "bg-amber text-ink" : dim ? "text-white/35" : "text-white"}`}>
      <span className="truncate font-display text-xl uppercase leading-tight sm:text-2xl">{label}</span>
      <span className="flex shrink-0 items-center gap-2">
        {value && <span className={`font-mono text-[11px] uppercase tracking-wider ${on ? "text-ink/70" : "text-white/50"}`}>{value}</span>}
        {badge && (
          <span className={`px-2 py-0.5 text-[9px] font-bold uppercase tracking-[0.2em] ${on ? "bg-ink/15 text-ink" : "bg-white/10 text-white/70"}`}>{badge}</span>
        )}
      </span>
    </div>
  );
}

export function Pill({ children, on = false }: { children: ReactNode; on?: boolean }) {
  return (
    <span className={`cut-sm px-3 py-1.5 text-[10px] font-bold uppercase tracking-[0.18em] ${on ? "bg-amber text-ink" : "bg-white/12 text-white"}`}>{children}</span>
  );
}

/** Lane colors in fret order, for the editor's mini highway. */
export const fretColors = [lanes.green, lanes.red, lanes.yellow, lanes.blue, lanes.orange];

/** The editor's highway from above: gems coming down toward the strike line (the cursor), where two sit lit. */
const editorNotes: { lane: number; y: number; len?: number; at?: boolean; hopo?: boolean }[] = [
  { lane: 1, y: 82, at: true },
  { lane: 2, y: 82, at: true },
  { lane: 0, y: 66 },
  { lane: 1, y: 52, hopo: true },
  { lane: 2, y: 40, len: 18 },
  { lane: 3, y: 26 },
  { lane: 1, y: 14 },
  { lane: 4, y: 6 },
];

export function EditorHighway() {
  return (
    <div className="relative mx-auto h-56 max-w-72 overflow-hidden border-x border-white/15 bg-[linear-gradient(to_bottom,transparent,rgb(255_255_255/0.05))]">
      {[1, 2, 3, 4].map((i) => (
        <span key={i} className="absolute inset-y-0 w-px bg-white/8" style={{ left: `${i * 20}%` }} />
      ))}
      {[10, 30, 50, 70].map((y) => (
        <span key={y} className="absolute inset-x-0 h-px bg-white/12" style={{ top: `${y}%` }} />
      ))}
      {editorNotes.map((n) => (
        <span key={`${n.lane}-${n.y}`}>
          {n.len && (
            <span
              className="absolute w-1.5 -translate-x-1/2 rounded-full opacity-70"
              style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y - n.len}%`, height: `${n.len}%`, background: fretColors[n.lane] }}
            />
          )}
          <span
            className={`absolute size-6 -translate-x-1/2 -translate-y-1/2 rounded-full ${n.hopo ? "ring-4 ring-inset ring-white/80" : ""} ${n.at ? "shadow-[0_0_0_3px_white,0_0_18px_4px_rgb(255_255_255/0.6)]" : ""}`}
            style={{ left: `${n.lane * 20 + 10}%`, top: `${n.y}%`, background: fretColors[n.lane] }}
          />
        </span>
      ))}
      <span className="absolute inset-x-0 h-0.5 bg-white/70" style={{ top: "82%" }} />
      {fretColors.map((c, i) => (
        <span
          key={c + i}
          className="absolute size-7 -translate-x-1/2 -translate-y-1/2 rounded-full border-[3px]"
          style={{ left: `${i * 20 + 10}%`, top: "82%", borderColor: c }}
        />
      ))}
    </div>
  );
}

/** The chart editor: snap and position pills over the highway. */
export function EditorScreen() {
  return (
    <Screen eyebrow="Studio · Chart editor" title="Escape from Chaosland" footer="↑↓ Step · A S D F G Toggle · Space Play · T Test · Esc Menu">
      <div className="mb-4 flex flex-wrap gap-2">
        <Pill on>Snap 1/16</Pill>
        <Pill>Bar 29.2</Pill>
        <Pill>Guitar expert</Pill>
        <Pill>Unsaved</Pill>
      </div>
      <EditorHighway />
    </Screen>
  );
}

/** The results page after a run: score, verified rank and the chart rating rows. */
export function ResultsScreen() {
  return (
    <Screen eyebrow="Your song · Encore!" title="183,489" footer="↑↓ Choose · Enter Select · Esc Main menu">
      <div className="mb-4 flex gap-6 font-display text-2xl text-white">
        <span>
          91%<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Accuracy</span>
        </span>
        <span>
          87<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Best streak</span>
        </span>
        <span className="text-amber">
          #4<span className="block font-sans text-[9px] font-bold uppercase tracking-[0.2em] text-white/45">Verified rank</span>
        </span>
      </div>
      <Row label="Play again" value="Guitar expert" />
      <Row label="▲ Good chart" badge="Your rating" on />
      <Row label="▼ Bad chart" />
      <Row label="Main menu" />
    </Screen>
  );
}

/** What Riffover keeps on your PC, as plain files. */
export function FilesScreen() {
  return (
    <Screen eyebrow="On your PC" title="Riffover" footer="Plain files · back them up, move them, open them anywhere">
      <ul className="space-y-1.5 font-mono text-sm text-white/75">
        {[
          ["charts/", "songs you charted, every version"],
          ["songs/", "free songs you downloaded"],
          ["explore/", "what came from your sources"],
          ["replays/", "your runs, waiting to upload"],
          ["scores.json", "every best, per version"],
        ].map(([name, what]) => (
          <li key={name} className="flex flex-col sm:flex-row sm:justify-between sm:gap-4">
            <span className="text-white">{name}</span>
            <span className="text-white/45 sm:text-right">{what}</span>
          </li>
        ))}
      </ul>
    </Screen>
  );
}

/** EXPLORE's charts for the song playing (what GET CHART opens), best rated first. */
export function ExploreScreen() {
  return (
    <Screen eyebrow="Charts for the song playing" title="Explore" footer="◀▶ Choose button · Enter Get · Esc Back to list">
      <div className="mb-4 flex gap-5 text-[10px] font-bold uppercase tracking-[0.2em] text-white/45">
        <span>Catalog</span>
        <span className="border-b-2 border-amber pb-1 text-white">For this song</span>
        <span>On this PC</span>
      </div>
      {[
        { by: "Hand-made · by a charter", rating: "94% ▲ · 210", on: true },
        { by: "Hand-made · by another charter", rating: "81% ▲ · 32", on: false },
        { by: "Generated", rating: "No ratings yet", on: false },
      ].map((r) => (
        <div key={r.by} className={`-mx-3 cut-sm px-3 py-2 ${r.on ? "bg-white/10" : ""}`}>
          <p className="font-display text-xl uppercase leading-tight text-white">Your song</p>
          <p className="text-xs text-white/55">
            {r.by} · <span style={{ color: r.on ? lanes.green : undefined }}>{r.rating}</span>
          </p>
        </div>
      ))}
      <div className="mt-4 flex flex-wrap gap-2">
        <Pill on>Get · 9.6 MB</Pill>
        <Pill>Switch source</Pill>
        <Pill>Delete</Pill>
      </div>
    </Screen>
  );
}

/** Part select with a full band: each player picks in their own column, and a seat no one has joined just dims. */
const seats = [
  { player: "P1", part: "Guitar", difficulty: "Expert", color: lanes.green },
  { player: "P2", part: "Bass", difficulty: "Hard", color: lanes.red },
  { player: "P3", part: "Drums", difficulty: "Medium", color: lanes.yellow },
  { player: "P4", part: null, difficulty: null, color: lanes.blue },
];

export function PartsScreen() {
  return (
    <Screen eyebrow="Part select · 3 players" title="Your song" footer="Green or Start Join · Red Leave · Enter Ready">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
        {seats.map((s) => (
          <div
            key={s.player}
            className={`flex min-w-0 flex-col cut-sm border-t-4 bg-white/6 px-3 pt-2.5 pb-3 ${s.part ? "" : "opacity-45"}`}
            style={{ borderColor: s.color }}
          >
            <span className="font-mono text-[10px] uppercase tracking-widest" style={{ color: s.color }}>
              {s.player}
            </span>
            {s.part ? (
              <>
                <span className="mt-1 truncate font-display text-2xl uppercase leading-none text-white">{s.part}</span>
                <span className="mt-1.5 truncate font-mono text-[10px] uppercase tracking-wider text-white/55">{s.difficulty}</span>
                <span className="mt-3 w-fit bg-amber px-1.5 py-0.5 text-[9px] font-bold uppercase tracking-[0.2em] text-ink">Ready</span>
              </>
            ) : (
              <>
                <span className="mt-1 font-display text-2xl uppercase leading-none text-white/70">Open</span>
                <span className="mt-1.5 font-mono text-[10px] uppercase tracking-wider text-white/55">Press Green</span>
                <span className="mt-3 w-fit bg-white/10 px-1.5 py-0.5 text-[9px] font-bold uppercase tracking-[0.2em] text-white/70">To join</span>
              </>
            )}
          </div>
        ))}
      </div>
    </Screen>
  );
}

/** RECORD's TAKE page, after the song ends: save the take as a version, line it up, or go again. */
export function TakeScreen() {
  return (
    <Screen eyebrow="Studio · Record" title="Take 2" footer="↑↓ Choose · Enter Select">
      <Row label="Save as a version" on />
      <Row label="Line up notes" value="Gently" />
      <Row label="Try again" />
      <Row label="Take 1" dim />
      <p className="mt-4 text-sm leading-snug text-white/60">Hard, Medium and Easy are made from your Expert.</p>
    </Screen>
  );
}

/**
 * A room avatar as the game draws one: a 5 by 5 pixel face, mirrored left to right, on a dark square tinted with
 * the player's color. `rows` is the left three columns of each row as bits (the right two mirror them).
 */
function PixelAvatar({ rows, color }: { rows: string[]; color: string }) {
  const cells = rows.flatMap((r) => [...r, r[1], r[0]]);
  return (
    <span
      className="grid size-11 shrink-0 grid-cols-5 gap-0 border border-white/12 p-1.5 sm:size-12"
      style={{ background: `color-mix(in srgb, ${color}, #0b0812 82%)` }}
    >
      {cells.map((on, i) => (
        <span key={i} className="block aspect-square" style={{ background: on === "1" ? color : "transparent" }} />
      ))}
    </span>
  );
}

/** The room's places: who's in, their tags and what they picked, then the open places with the room's code. */
const roomCode = "4FX-HPW";
const places: { name: string; tags: string; status: string; ready: boolean; color: string; face: string[] }[] = [
  { name: "Sam", tags: "Host", status: "Guitar · Expert · Ready", ready: true, color: lanes.orange, face: ["010", "111", "101", "111", "010"] },
  { name: "Jo", tags: "You", status: "Drums · Hard · Ready", ready: true, color: "#ff2e88", face: ["111", "010", "011", "000", "111"] },
  { name: "Player 3", tags: "Guest", status: "In the room", ready: false, color: lanes.blue, face: ["001", "110", "100", "010", "101"] },
];

/** PLAY ONLINE's room page, the lobby: the room code, the four places, and the host's mode. */
export function RoomScreen() {
  return (
    <Screen eyebrow={`Room · ${roomCode}`} title="Play online" footer="Host starts the song · Esc Room page">
      <div className="mb-4 flex flex-wrap gap-2">
        <Pill on>Band</Pill>
        <Pill>Head to head</Pill>
        <Pill>Friends + code</Pill>
      </div>
      <ul className="space-y-2.5">
        {places.map((p) => (
          <li key={p.name} className="flex min-w-0 items-center gap-3">
            <PixelAvatar rows={p.face} color={p.color} />
            <div className="min-w-0">
              <p className="flex min-w-0 items-baseline gap-2.5">
                <span className="truncate text-lg font-bold leading-tight text-white">{p.name}</span>
                <span className="shrink-0 text-[9px] font-bold uppercase tracking-[0.24em] text-amber">{p.tags}</span>
              </p>
              <p className="mt-0.5 flex items-center gap-2 truncate text-[10px] font-bold uppercase tracking-[0.2em] text-white/60">
                <span aria-hidden="true" className={`size-2 shrink-0 rounded-full ${p.ready ? "bg-amber" : "bg-white/35"}`} />
                <span className="truncate">{p.status}</span>
              </p>
            </div>
          </li>
        ))}
        <li className="flex min-w-0 items-center gap-3 opacity-60">
          <span className="grid size-11 shrink-0 place-items-center border border-white/25 text-2xl font-light leading-none text-white/70 sm:size-12">+</span>
          <div className="min-w-0">
            <p className="text-lg font-bold leading-tight text-white/80">Open</p>
            <p className="mt-0.5 flex items-center gap-2 truncate text-[10px] font-bold uppercase tracking-[0.2em] text-white/60">
              <span aria-hidden="true" className="size-2 shrink-0 rounded-full bg-white/35" />
              <span className="truncate">Friends join with {roomCode}</span>
            </p>
          </div>
        </li>
      </ul>
    </Screen>
  );
}
