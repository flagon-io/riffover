import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Features";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Features", line: "Any song your music app plays. Up to four players, on one PC or online. Charts you make." });
}
