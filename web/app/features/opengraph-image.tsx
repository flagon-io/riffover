import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Features";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Features", line: "Any song your music app plays, on guitar or drums, at four difficulties." });
}
