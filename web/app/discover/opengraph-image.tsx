import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Discover free songs and charts";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Discover", line: "Free, openly licensed songs and charts to play in Riffover, credited every time." });
}
