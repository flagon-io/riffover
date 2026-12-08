import Closer from "@/components/sections/Closer";
import Features from "@/components/sections/Features";
import Related from "@/components/sections/Related";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/features",
  title: "Features",
  description:
    "Chart any song your music app plays and play it on guitar, bass, drums or vocals. Up to four players on one PC, or online in a room with friends: BAND or HEAD TO HEAD. RECORD, edit and publish your own charts, find free songs in Explore, and keep everything on your PC.",
});

export default function FeaturesPage() {
  return (
    <>
      <Features />
      <Related
        links={[
          { href: "/how-it-works", title: "How it works", line: "From a song in your music app to the stage in three steps." },
          { href: "/docs/getting-started#online-play", title: "Play online", line: "Open a room, send the code, and play one song together from up to four PCs." },
          { href: "/docs/importing-charts", title: "Bring your charts", line: "Play the community song folders and .sng files you already have." },
        ]}
      />
      <Closer />
    </>
  );
}
