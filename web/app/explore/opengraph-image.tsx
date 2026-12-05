import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Explore free songs and charts";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Explore", line: "Free, openly licensed songs and charts to play in Riffover, credited every time." });
}
