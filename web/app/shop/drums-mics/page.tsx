import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/drums-mics",
  title: "Drums & mics",
  image: "/shop/opengraph-image",
  description: "Electronic drum kits with USB-MIDI and USB microphones that need no audio interface.",
});

export default function ShopDrumsMics() {
  return <ShopView category="drums-mics" />;
}
