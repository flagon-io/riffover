import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Download";
export const size = ogSize;
export const contentType = ogContentType;

export default function Image() {
  return ogImage({ title: "Download", line: "Pre-alpha dev builds, on Windows today. Pay what you want, even nothing." });
}
