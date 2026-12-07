"use client";

import * as Sentry from "@sentry/nextjs";
import { useEffect } from "react";

/**
 * The last resort: the root layout itself broke, so nothing of the site's frame (fonts, styles, nav) can be
 * trusted. Reports the error and says so plainly in the brand's colors with inline styles. app/error.tsx handles
 * everything short of this.
 */
export default function GlobalError({ error }: { error: Error & { digest?: string } }) {
  useEffect(() => {
    Sentry.captureException(error);
  }, [error]);

  return (
    <html lang="en">
      <body style={{ margin: 0, minHeight: "100vh", display: "grid", placeItems: "center", background: "#06040a", color: "#f2f0ec", fontFamily: "system-ui, sans-serif", textAlign: "center", padding: "2rem" }}>
        <main>
          <p style={{ color: "#ffb22e", fontSize: 12, fontWeight: 700, letterSpacing: "0.22em", textTransform: "uppercase" }}>Error · Dropped note</p>
          <h1 style={{ fontSize: "clamp(2rem, 8vw, 4rem)", textTransform: "uppercase", margin: "1rem 0" }}>Riffover.com didn&apos;t load.</h1>
          <p style={{ opacity: 0.7, maxWidth: "28rem", margin: "0 auto 2rem" }}>Something went wrong on our side. Try again in a moment. The game keeps working without this site.</p>
          {/* A full reload, not a client navigation: the app's own frame is what broke. */}
          <button type="button" onClick={() => window.location.reload()} style={{ color: "#06040a", background: "#ffb22e", border: 0, padding: "0.75rem 1.5rem", fontWeight: 700, font: "inherit", cursor: "pointer" }}>
            Reload
          </button>
        </main>
      </body>
    </html>
  );
}
