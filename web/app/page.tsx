import Closer from "@/components/sections/Closer";
import Gameplay from "@/components/sections/Gameplay";
import Hero from "@/components/sections/Hero";
import Setlist from "@/components/sections/Setlist";
import { Statement, WorksWith } from "@/components/sections/Statement";
import Steps from "@/components/sections/Steps";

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
      <Steps />
      <Gameplay />
      <Closer />
    </>
  );
}
