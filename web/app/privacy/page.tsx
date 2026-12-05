import DraftLegal from "@/components/DraftLegal";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = { ...pageMetadata({ path: "/privacy", title: "Privacy Statement (draft)", description: "Draft Privacy Statement for Riffover accounts, pending legal review." }), robots: { index: false } };

export default function Privacy() {
  return (
    <DraftLegal
      title="Privacy Statement"
      intro={<p>Riffover is operated by Flagon, Inc. This page is a placeholder outline. The final statement will replace it after legal review.</p>}
      sections={[
        { heading: "Who we are", note: "To be written: the operator (Flagon, Inc.) and how to contact us about privacy." },
        { heading: "What an account stores", note: "To be written: the details collected at sign-up (email, username, country or region, email preference) and for uploads." },
        { heading: "How it's used", note: "To be written: running accounts and the marketplace, security, and product emails for those who opt in." },
        { heading: "Site analytics", note: "To be written: the site counts page views and visits with Vercel Web Analytics, which uses no cookies and doesn't identify individual visitors." },
        { heading: "Who it's shared with", note: "To be written: the service providers that host the site, its database and its file storage." },
        { heading: "Your choices", note: "To be written: changing your details and email preference, and asking for your data or for deletion." },
        { heading: "Changes to this statement", note: "To be written: how changes are announced." },
      ]}
    />
  );
}
