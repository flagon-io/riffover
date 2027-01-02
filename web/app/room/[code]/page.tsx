import type { Metadata } from "next";
import { Suspense } from "react";
import { HeroBackdrop } from "@/components/PageHero";
import { Loading, SkeletonBlock, SkeletonButton, SkeletonLine } from "@/components/skeleton";
import { Button } from "@/components/ui";
import { prettyRoomCode, roomCode, roomDeepLink } from "@/lib/rooms";

const description = "A friend is waiting in a Riffover room. Open the game and play the same song together.";

// The same for every room: a preview in a chat never repeats the code, and search engines never list one.
export const metadata: Metadata = {
  title: "Join a room",
  description,
  robots: { index: false },
  referrer: "same-origin",
  openGraph: { title: { absolute: "Come play Riffover with me" }, description },
  twitter: { card: "summary_large_image", title: { absolute: "Come play Riffover with me" }, description },
};

/** Any code can be in the address, so the page renders per request. */
export const instant = false;

type Props = { params: Promise<{ code: string }> };

/**
 * riffover.com/room/K7Q-2MX: the link COPY INVITE LINK in the game gives out, for chats that don't turn riffover://
 * links into something to click. It never asks the relay about the room, so it can't be used to find one.
 */
export default function RoomPage({ params }: Props) {
  return (
    <section className="relative isolate overflow-hidden bg-night px-5 pt-16 pb-24 sm:pt-24">
      <HeroBackdrop glow="steps" seed={53} className="inset-x-0 top-0 h-[26rem]" />
      <div className="relative mx-auto max-w-xl">
        <p className="eyebrow text-[11px] text-amber">You&apos;re invited</p>
        <h1 className="mt-3 font-display text-5xl uppercase leading-[0.95] sm:text-6xl">Join the room</h1>
        <div className="mt-8 border-t border-white/10 pt-8">
          <Suspense fallback={<RoomSkeleton />}>
            <Room params={params} />
          </Suspense>
        </div>
      </div>
    </section>
  );
}

function RoomSkeleton() {
  return (
    <Loading>
      <SkeletonLine className="text-lg" width="80%" />
      <SkeletonBlock className="mt-6 h-28 w-full" />
      <div className="mt-6 flex gap-3">
        <SkeletonButton>Open in Riffover</SkeletonButton>
        <SkeletonButton>Get Riffover</SkeletonButton>
      </div>
    </Loading>
  );
}

async function Room({ params }: Props) {
  const code = roomCode((await params).code);
  if (!code)
    return (
      <div className="space-y-6">
        <p className="text-lg text-white/80">
          This link doesn&apos;t have a whole room code in it. Codes are six letters and numbers, like K7Q-2MX: ask your friend to send theirs again.
        </p>
        <Button href="/download" variant="ghost">
          Get Riffover
        </Button>
      </div>
    );

  return (
    <div className="space-y-6">
      <p className="text-lg text-white/80">A friend wants to play with you. You don&apos;t need an account to join.</p>
      <div className="border-y border-white/10 py-5">
        <p className="eyebrow text-[10px] text-white/60">Room code</p>
        <p className="mt-1 font-display text-6xl leading-none tracking-wide text-amber">{prettyRoomCode(code)}</p>
      </div>
      <div className="flex flex-wrap gap-3">
        <Button href={roomDeepLink(code)}>Open in Riffover</Button>
        <Button href="/download" variant="ghost">
          Get Riffover
        </Button>
      </div>
      <ul className="list-disc space-y-2 pl-5 text-sm text-white/65 marker:text-amber">
        <li>New here? Get Riffover for Windows, macOS or Linux, start it once, then come back and press Open in Riffover.</li>
        <li>Nothing opens? In the game, choose PLAY → PLAY ONLINE → JOIN A ROOM and type the code.</li>
        <li>A room closes once everyone has left. If the game can&apos;t find it, ask your friend for a new link.</li>
      </ul>
    </div>
  );
}
