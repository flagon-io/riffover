import Band from "@/components/sections/Band";
import Closer from "@/components/sections/Closer";
import Hero from "@/components/sections/Hero";
import Make from "@/components/sections/Make";
import Setlist from "@/components/sections/Setlist";
import Show from "@/components/sections/Show";
import { Statement } from "@/components/sections/Statement";
import Steps from "@/components/sections/Steps";
import Yours from "@/components/sections/Yours";
import { JsonLd, videoGame } from "@/lib/jsonld";

/** The site is static; fail the build if anything makes a page render per request. */
export const ensureStatic = "navigation";

export const metadata = { alternates: { canonical: "/" } };

/*
 * The story: the promise (hero), the four pillars that make Riffover more than another rhythm game (Statement),
 * then each pillar in turn: your music (Setlist, then the three steps from your music app to the stage), your band
 * (local and online multiplayer), your charts (STUDIO), the show itself, and what stays yours.
 */
export default function Home() {
  return (
    <>
      <Hero />
      <Statement />
      <Setlist />
      <Steps />
      <Band />
      <Make />
      <Show />
      <Yours />
      <Closer />
      <JsonLd data={[videoGame()]} />
    </>
  );
}
