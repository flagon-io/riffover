import Closer from "@/components/sections/Closer";
import Features from "@/components/sections/Features";
import Related from "@/components/sections/Related";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/features",
  title: "Features",
  description: "Guitar or drums on any song, four difficulties, Surge, real guitar controllers, a stage that reacts to you, optional leaderboards, and a setlist that is your own library.",
});

export default function FeaturesPage() {
  return (
    <>
      <Features as="h1" />
      <Related
        links={[
          { href: "/how-it-works", title: "How it works", line: "From a song in your music app to the stage in three steps." },
          { href: "/discover", title: "Free songs", line: "Openly licensed songs with charts, ready to play with no music app at all." },
          { href: "/docs/importing-charts", title: "Bring your charts", line: "Play the community song folders and .sng files you already have." },
        ]}
      />
      <Closer />
    </>
  );
}
