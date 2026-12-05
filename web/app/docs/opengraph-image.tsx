import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Docs";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Docs", line: "Get started, make songs and charts, import community charts, run your own source." });
}
