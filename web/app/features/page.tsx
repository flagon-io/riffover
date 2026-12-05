import Closer from "@/components/sections/Closer";
import Features from "@/components/sections/Features";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/features",
  title: "Features",
  description: "Guitar or drums on any song, four difficulties, Surge, real guitar controllers, and a setlist that is your own library.",
});

export default function FeaturesPage() {
  return (
    <>
      <Features as="h1" />
      <Closer />
    </>
  );
}
