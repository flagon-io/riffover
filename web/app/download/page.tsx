import Get from "@/components/sections/Get";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/download",
  title: "Download",
  description: "Pre-alpha dev builds of Riffover for Windows 10 and 11: unstable, untested, straight from the work in progress, and not even early access yet. Free and open source.",
});

export default function Download() {
  return <Get as="h1" />;
}
