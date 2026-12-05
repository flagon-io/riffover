import Closer from "@/components/sections/Closer";
import Related from "@/components/sections/Related";
import Steps from "@/components/sections/Steps";
import { WorksWith } from "@/components/sections/Statement";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/how-it-works",
  title: "How it works",
  description: "Start a song in your music app, let Riffover learn it in one listen in STUDIO, then PLAY it on stage.",
});

export default function HowItWorks() {
  return (
    <>
      <Steps as="h1" />
      <WorksWith />
      <Related
        links={[
          { href: "/features", title: "Features", line: "Guitar or drums, four difficulties, Surge and real guitar controllers." },
          { href: "/faq", title: "FAQ", line: "Which music apps work, what happens to your audio, and latency." },
          { href: "/docs/creating-content", title: "Make a chart", line: "Make songs and charts of your own and share them on Discover." },
        ]}
      />
      <Closer />
    </>
  );
}
