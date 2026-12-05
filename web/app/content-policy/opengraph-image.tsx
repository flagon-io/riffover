import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Content policy";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Content policy", line: "Charts for any song; audio only when it's yours or openly licensed." });
}
