import { ogContentType, ogImage, ogSize } from "@/lib/og";

export const alt = "Riffover: Join a room";
export const size = ogSize;
export const contentType = ogContentType;

/** The same picture for every room: no code in it. */
export default function Image() {
  return ogImage({ title: "Come play", line: "A friend is waiting in a Riffover room. Open the game and play the same song together." });
}
