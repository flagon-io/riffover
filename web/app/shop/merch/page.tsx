import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/merch",
  title: "Merch",
  image: "/shop/opengraph-image",
  description: "Riffover shirts and stickers, coming soon.",
});

export default function ShopMerch() {
  return <ShopView category="merch" />;
}
