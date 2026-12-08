import Closer from "@/components/sections/Closer";
import HowChapters from "@/components/sections/HowChapters";
import Modes from "@/components/sections/Modes";
import Related from "@/components/sections/Related";
import Steps from "@/components/sections/Steps";
import { WorksWith } from "@/components/sections/Statement";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/how-it-works",
  title: "How it works",
  description:
    "Play a song in your music app, AUTO CHART it in STUDIO, and play it on stage. Call in up to three friends on one PC, or open a room online and send the code. RECORD your own take, fix any chart in the editor, publish it to Explore, and prove your scores.",
});

/*
 * In the order a player meets things: the first song (three steps), the three modes, then local and online
 * multiplayer, STUDIO's versions, RECORD and the editor, EXPLORE, scores and ratings, and what stays theirs. What it works with and where to go next close it.
 */
export default function HowItWorks() {
  return (
    <>
      <Steps as="h1" />
      <Modes />
      <HowChapters />
      <WorksWith />
      <Related
        links={[
          { href: "/features", title: "Features", line: "Guitar, bass and drums, local and online multiplayer, Surge, and real guitars and drum kits." },
          { href: "/faq", title: "FAQ", line: "Which music apps work, what happens to your audio, and latency." },
          { href: "/docs/creating-content", title: "Make a chart", line: "Make songs and charts of your own and share them on Explore." },
        ]}
      />
      <Closer />
    </>
  );
}
