import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Shop";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Shop", line: "Guitars, drum kits, mics and gear, and merch on the way." });
}
