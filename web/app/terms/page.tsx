import DraftLegal from "@/components/DraftLegal";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = { ...pageMetadata({ path: "/terms", title: "Terms of Service (draft)", description: "Draft Terms of Service for Riffover accounts and Explore, pending legal review.", image: "/opengraph-image" }), robots: { index: false } };

export default function Terms() {
  return (
    <DraftLegal
      title="Terms of Service"
      intro={<p>Riffover is operated by Flagon, Inc. This page is a placeholder outline. The final terms will replace it after legal review.</p>}
      sections={[
        { heading: "Who we are", note: "To be written: the operator (Flagon, Inc.) and how to contact us." },
        { heading: "Your account", note: "To be written: eligibility, keeping your account secure, and closing an account." },
        { heading: "Content you upload", note: "To be written: what you may upload, the licenses involved, and how the content policy and review apply." },
        { heading: "Takedowns and removal", note: "To be written: how infringement reports are handled and when content or accounts may be removed." },
        { heading: "Supporting Riffover", note: "To be written: Riffover is free to download. Supporting it on the download page is an optional tip in an amount you pick; it unlocks nothing in the game and earns a SUPPORTER badge on your profile. Stripe processes payments and sends the receipt. How to ask for a refund." },
        { heading: "The game and the site", note: "To be written: the status of pre-release software and the site's services." },
        { heading: "Changes to these terms", note: "To be written: how changes are announced." },
      ]}
    />
  );
}
