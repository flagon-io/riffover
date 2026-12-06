import Download from "@/components/sections/Download";
import { JsonLd, breadcrumbs, videoGame } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";
import { priceSentence } from "@/lib/server/price";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/download",
  title: "Download",
  description: `Download Riffover: pre-alpha dev builds for Windows 10 and 11, the only system it runs on today. Unstable, untested, straight from the work in progress, and not even early access yet. Open source. ${priceSentence()}`,
});

export default function DownloadPage() {
  return (
    <>
      <Download />
      <JsonLd data={[videoGame({ downloadUrl: `${site.url}/download` }), breadcrumbs([{ name: "Download", path: "/download" }])]} />
    </>
  );
}
