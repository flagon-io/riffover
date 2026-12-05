import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/accessories",
  title: "Accessories",
  image: "/shop/opengraph-image",
  description: "Receivers, wall hangers and upgrades for your guitar controller.",
});

export default function ShopAccessories() {
  return <ShopView category="accessories" />;
}
