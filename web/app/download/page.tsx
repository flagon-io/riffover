import Download from "@/components/sections/Download";
import { JsonLd, breadcrumbs, videoGame } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/download",
  title: "Download",
  description: `Download Riffover free for Windows, macOS and Linux: pre-alpha dev builds, unstable and straight from the work in progress. Then call in the band: up to four players on one PC, or online with friends.`,
});

export default function DownloadPage() {
  return (
    <>
      <Download />
      <JsonLd data={[videoGame({ downloadUrl: `${site.url}/download` }), breadcrumbs([{ name: "Download", path: "/download" }])]} />
    </>
  );
}
