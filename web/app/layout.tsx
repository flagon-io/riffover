import type { Metadata, Viewport } from "next";
import { Anton, Geist_Mono, Instrument_Sans } from "next/font/google";
import Link from "next/link";
import Nav from "@/components/Nav";
import Footer from "@/components/sections/Footer";
import VisitorCounts from "@/components/VisitorCounts";
import { JsonLd, organization, website } from "@/lib/jsonld";
import { site } from "@/lib/site";
import "./globals.css";

const sans = Instrument_Sans({ subsets: ["latin"], variable: "--font-instrument", axes: ["wdth"] });
const display = Anton({ weight: "400", subsets: ["latin"], variable: "--font-anton" });
const mono = Geist_Mono({ subsets: ["latin"], variable: "--font-geist-mono" });

export const metadata: Metadata = {
  metadataBase: new URL(site.url),
  title: { default: site.title, template: `%s · ${site.name}` },
  description: site.description,
  openGraph: {
    title: { default: site.title, template: `%s · ${site.name}` },
    description: "Play the songs you love: if your music app plays it, Riffover can chart it. Bring up to three friends, on one PC or online, and make charts of your own.",
    url: site.url,
    siteName: site.name,
    type: "website",
    locale: "en_US",
  },
  twitter: {
    card: "summary_large_image",
    title: site.title,
    description: "Play the songs you love: if your music app plays it, Riffover can chart it. Bring up to three friends, on one PC or online, and make charts of your own.",
  },
};

export const viewport: Viewport = {
  themeColor: "#06040a",
  colorScheme: "dark",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en" data-scroll-behavior="smooth" className={`${sans.variable} ${display.variable} ${mono.variable} scroll-smooth antialiased`}>
      <body className="flex min-h-svh flex-col bg-ink font-sans text-white">
        <a href="#main" className="cut-sm sr-only z-[80] bg-amber px-4 py-2 text-sm font-bold text-black focus:not-sr-only focus:fixed focus:top-3 focus:left-3">
          Skip to content
        </a>
        <aside id="top" aria-label="Pre-alpha notice" className="relative z-[60] bg-amber text-black">
          <p className="mx-auto flex h-9 max-w-7xl items-center justify-center gap-2 px-5 text-center text-[11px] font-bold uppercase tracking-[0.14em] sm:text-xs">
            <span className="hidden sm:inline">Pre-alpha: unstable dev builds, not even early access yet ·</span>
            <Link href="/download" className="underline underline-offset-4 hover:no-underline">
              Try a dev build →
            </Link>
          </p>
        </aside>
        <Nav />
        <main id="main" tabIndex={-1} className="flex flex-1 flex-col outline-none">
          {children}
        </main>
        <Footer />
        <JsonLd data={[organization(), website()]} />
        {/* Vercel serves the analytics script; anywhere else it would 404 and log a console error. */}
        {process.env.VERCEL && <VisitorCounts />}
      </body>
    </html>
  );
}
