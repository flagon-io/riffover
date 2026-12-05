import Closer from "@/components/sections/Closer";
import Gameplay from "@/components/sections/Gameplay";
import Steps from "@/components/sections/Steps";
import { WorksWith } from "@/components/sections/Statement";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/how-it-works",
  title: "How it works",
  description: "Start a song in your music app, let Riffover learn it in one listen, then play it on stage.",
});

export default function HowItWorks() {
  return (
    <>
      <Steps as="h1" />
      <Gameplay />
      <WorksWith />
      <Closer />
    </>
  );
}
