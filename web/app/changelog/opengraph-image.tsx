import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Changelog";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Changelog", line: "What's in each Riffover release, and what's coming next." });
}
