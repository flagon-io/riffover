import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop/guitars",
  title: "Guitars",
  image: "/shop/opengraph-image",
  description: "Guitar controllers for Riffover on PC: which work with the default layout, which need a quick bind.",
});

export default function ShopGuitars() {
  return <ShopView category="guitars" />;
}
