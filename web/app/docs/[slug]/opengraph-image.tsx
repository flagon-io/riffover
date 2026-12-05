import { ogContentType, ogImage, ogSize } from "@/lib/og";
import { getDocs } from "../data";

export const alt = "Riffover docs";
export const size = ogSize;
export const contentType = ogContentType;

export async function generateStaticParams() {
  return (await getDocs()).map((d) => ({ slug: d.slug }));
}

export default async function Image({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const doc = (await getDocs()).find((d) => d.slug === slug);
  return ogImage({ title: doc?.title ?? "Docs", line: doc?.description ?? "Riffover documentation." });
}
