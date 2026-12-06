import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/mics",
  title: "Mics",
  image: "/shop/opengraph-image",
  description: "USB microphones that plug straight in, with no audio interface.",
});

export default function ShopMics() {
  return <ShopView category="mics" />;
}
