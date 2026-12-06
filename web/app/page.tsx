import Band from "@/components/sections/Band";
import Closer from "@/components/sections/Closer";
import Hero from "@/components/sections/Hero";
import Modes from "@/components/sections/Modes";
import Setlist from "@/components/sections/Setlist";
import Show from "@/components/sections/Show";
import { Statement, WorksWith } from "@/components/sections/Statement";
import Steps from "@/components/sections/Steps";
import { JsonLd, videoGame } from "@/lib/jsonld";

/** The site is static; fail the build if anything makes a page render per request. */
export const ensureStatic = "navigation";

export const metadata = { alternates: { canonical: "/" } };

export default function Home() {
  return (
    <>
      <Hero />
      <Statement />
      <WorksWith />
      <Setlist />
      <Band />
      <Modes />
      <Steps />
      <Show />
      <Closer />
      <JsonLd data={[videoGame()]} />
    </>
  );
}
