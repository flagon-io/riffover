import Faq from "@/components/sections/Faq";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/faq",
  title: "FAQ",
  description: "Which music apps work, what happens to your audio, accounts, guitars, latency, and more.",
});

export default function FaqPage() {
  return <Faq as="h1" />;
}
