import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: FAQ";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "FAQ", line: "Music apps, playing online with friends, your audio, accounts and guitars, answered." });
}
