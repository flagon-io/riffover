import Closer from "@/components/sections/Closer";
import Features from "@/components/sections/Features";
import Related from "@/components/sections/Related";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/features",
  title: "Features",
  description:
    "Play any song on guitar or drums, up to four players on one PC or online with friends, with electric Surge, CALIBRATE and real guitars and drum kits. Find free songs and community charts in Explore, AUTO CHART, RECORD, edit and publish your own, and post verified scores.",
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
