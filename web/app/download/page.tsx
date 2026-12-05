import Get from "@/components/sections/Get";
import { JsonLd, breadcrumbs, videoGame } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";
import { priceSentence } from "@/lib/server/price";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/download",
  title: "Download",
  description: `Pre-alpha dev builds of Riffover, for Windows 10 and 11 today with macOS and Linux planned: unstable, untested, straight from the work in progress, and not even early access yet. Open source. ${priceSentence()}`,
});

export default function Download() {
  return (
    <>
      <Get as="h1" />
      <JsonLd data={[videoGame({ downloadUrl: `${site.url}/download` }), breadcrumbs([{ name: "Download", path: "/download" }])]} />
    </>
  );
}
