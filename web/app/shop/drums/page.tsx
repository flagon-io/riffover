import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/drums",
  title: "Drums",
  image: "/shop/opengraph-image",
  description: "Electronic drum kits that connect to a computer over USB-MIDI.",
});

export default function ShopDrums() {
  return <ShopView category="drums" />;
}
