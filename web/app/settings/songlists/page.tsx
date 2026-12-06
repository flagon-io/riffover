import type { Metadata } from "next";
import { Suspense } from "react";
import ActionButton from "@/components/settings/ActionButton";
import { RowSkeleton, SettingsHeader, SettingsSection, SectionSkeleton } from "@/components/settings/Section";
import SonglistControls from "@/components/settings/SonglistControls";
import { Loading } from "@/components/skeleton";
import { listSonglists, NAME_MAX, type SonglistView } from "@/lib/server/songlists";
import { removeFromSonglist } from "../actions";
import { settingsUser } from "../user";

export const metadata: Metadata = { title: "Songlists" };

const when = (d: Date) => d.toLocaleDateString("en", { year: "numeric", month: "short", day: "numeric" });
const songs = (n: number) => <span className="eyebrow text-[11px] text-white/60">{n === 1 ? "1 song" : `${n} songs`}</span>;

export default function SonglistsSettingsPage() {
  return (
    <>
      <SettingsHeader
        group="Riffover"
        title="Songlists"
        intro="Your favorites and the songlists you made in the game. Changes here reach the game the next time it syncs."
      />
      <Suspense fallback={<SonglistsSkeleton />}>
        <Songlists />
      </Suspense>
    </>
  );
}

async function Songlists() {
  const user = await settingsUser("/settings/songlists");
  const lists = await listSonglists(user.id);
  if (lists.length === 0) return <Empty />;
  return (
    <>
      {lists.map((l) => (
        <List key={l.id} list={l} />
      ))}
    </>
  );
}

function Empty() {
  return (
    <SettingsSection title="Nothing here yet">
      <div className="border-l-2 border-amber/70 pl-4 text-sm leading-relaxed text-white/70">
        <p className="font-semibold text-white">Favorites and songlists are made in the game.</p>
        <p className="mt-1">
          In PLAY, press <span className="eyebrow text-[11px] text-white">F3</span> on a song (or <span className="eyebrow text-[11px] text-lane-yellow">Yellow</span> on a guitar) to
          favorite it or add it to a list. The game keeps them on your computer, and while it&apos;s signed in they sync here, where you can rename lists and tidy them up.
        </p>
      </div>
    </SettingsSection>
  );
}

function List({ list }: { list: SonglistView }) {
  return (
    <SettingsSection title={list.favorites ? "♥ Favorites" : list.name} aside={songs(list.songs.length)}>
      {!list.favorites && <SonglistControls id={list.id} name={list.name} max={NAME_MAX} />}
      {list.songs.length === 0 ? (
        <p className="text-sm text-white/60">{list.favorites ? "No favorites yet. Favorite a song in the game and it shows up here." : "No songs on this list yet."}</p>
      ) : (
        <ul className="border-t border-white/8">
          {list.songs.map((s) => (
            <li key={s.key} className="flex flex-col gap-3 border-b border-white/8 py-4 sm:flex-row sm:items-center sm:justify-between">
              <div className="min-w-0">
                <p className="truncate font-semibold text-white">{s.title || s.key}</p>
                <p className="mt-1 text-sm text-white/60">{[s.artist, `added ${when(s.addedAt)}`].filter(Boolean).join(" · ")}</p>
              </div>
              <ActionButton action={removeFromSonglist.bind(null, list.id, s.key)} label={`Remove ${s.title || s.key} from ${list.favorites ? "Favorites" : list.name}`}>
                Remove
              </ActionButton>
            </li>
          ))}
        </ul>
      )}
    </SettingsSection>
  );
}

function SonglistsSkeleton() {
  return (
    <Loading label="Loading your songlists…">
      <SectionSkeleton title="♥ Favorites">
        <div className="border-t border-white/8">
          <RowSkeleton />
          <RowSkeleton />
          <RowSkeleton />
        </div>
      </SectionSkeleton>
      <SectionSkeleton title="Songlist">
        <div className="flex gap-2">
          <span className="skeleton cut-sm block h-9 w-24" />
          <span className="skeleton cut-sm block h-9 w-24" />
        </div>
        <div className="border-t border-white/8">
          <RowSkeleton />
          <RowSkeleton />
        </div>
      </SectionSkeleton>
    </Loading>
  );
}
