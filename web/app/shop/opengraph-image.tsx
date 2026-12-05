import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Shop";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Shop", line: "Guitars and gear for playing Riffover, and merch on the way." });
}
