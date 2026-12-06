import Closer from "@/components/sections/Closer";
import Features from "@/components/sections/Features";
import Related from "@/components/sections/Related";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/features",
  title: "Features",
  description:
    "Play any song on guitar or drums, with Surge, real guitar controllers and a stage that plays along. Find free songs and charts in Explore, AUTO CHART, RECORD and edit your own, and keep it all on your PC, with optional verified leaderboards.",
});

export default function FeaturesPage() {
  return (
    <>
      <Features />
      <Related
        links={[
          { href: "/how-it-works", title: "How it works", line: "From a song in your music app to the stage in three steps." },
          { href: "/explore", title: "Free songs", line: "Openly licensed songs with charts, ready to play with no music app at all." },
          { href: "/docs/importing-charts", title: "Bring your charts", line: "Play the community song folders and .sng files you already have." },
        ]}
      />
      <Closer />
    </>
  );
}
