import ShopView from "@/components/shop/ShopView";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/shop",
  title: "Shop",
  description: "Guitar controllers for playing Riffover on PC, what each takes to set up, drum kits and mics, accessories, and merch on the way.",
});

export default function Shop() {
  return <ShopView />;
}
