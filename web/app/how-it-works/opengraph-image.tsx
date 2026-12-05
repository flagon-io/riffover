import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: How it works";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "How it works", line: "Play it once to learn it. Play it again to rock it." });
}
