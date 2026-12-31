import path from "node:path";
import type { NextConfig } from "next";
import { withSentryConfig } from "@sentry/nextjs/config";

/** api.riffover.com (and api.localhost in dev) is this same app, rooted at /api. */
const apiHost = [{ type: "host" as const, value: "api\..+" }];
/** The site's own hosts, where /api redirects to the API host so it has one address. */
const siteHost = [{ type: "host" as const, value: "(www\.)?riffover\.com" }];

const nextConfig: NextConfig = {
  cacheComponents: true,
  partialPrefetching: true,
  reactCompiler: true,
  poweredByHeader: false,
  // PGlite (local dev database) loads its WebAssembly from its own package folder, so it isn't bundled.
  serverExternalPackages: ["@electric-sql/pglite", "pg"],
  // The source protocol, shared with the song server players run (packages/source), is TypeScript.
  transpilePackages: ["@riffover/source"],
  outputFileTracingRoot: path.join(__dirname, ".."),
  // Next's own trailing-slash redirect answers with a text body. The API must only ever answer JSON (a
  // trailing slash there is a JSON 404, per "no trailing slash"), so the site's redirect is a rule below.
  skipTrailingSlashRedirect: true,
  async rewrites() {
    return {
      beforeFiles: [
        // Rules apply in turn to the rewritten path, so the catch-all goes first: after it, "/api/…"
        // can't match "/" again (and the other order would turn "/" into "/api/api").
        { source: "/:path+", has: apiHost, destination: "/api/:path+" },
        { source: "/", has: apiHost, destination: "/api" },
      ],
      afterFiles: [],
      fallback: [],
    };
  },
  async redirects() {
    return [
      // Old /pricing links go to the download page (free, with optional support under it). Both spellings go
      // straight there, ahead of the trailing-slash rule below (the first rule that matches wins).
      { source: "/pricing", missing: apiHost, destination: "/download", permanent: true },
      { source: "/pricing/", missing: apiHost, destination: "/download", permanent: true },
      // Terms and Privacy are Flagon's (lib/site.ts), for all its products.
      { source: "/:page(terms|privacy)", missing: apiHost, destination: "https://www.flagon.io/:page", permanent: false },
      { source: "/:path+/", missing: apiHost, destination: "/:path+", permanent: true },
      // The marketplace is Explore now; old links (and older game builds' entry lookups) follow.
      { source: "/marketplace", missing: apiHost, destination: "/explore", permanent: true },
      { source: "/marketplace/:path+", missing: apiHost, destination: "/explore/:path+", permanent: true },
      { source: "/docs/creating-marketplace-content", missing: apiHost, destination: "/docs/creating-content", permanent: true },
      // Account settings moved to /settings (a sidebar of sections, each its own page).
      { source: "/account", missing: apiHost, destination: "/settings", permanent: true },
      { source: "/account/:path+", missing: apiHost, destination: "/settings", permanent: true },
      { source: "/settings", missing: apiHost, destination: "/settings/profile", permanent: false },
      { source: "/api", has: siteHost, destination: "https://api.riffover.com", permanent: true },
      { source: "/api/:path+", has: siteHost, destination: "https://api.riffover.com/:path+", permanent: true },
    ];
  },
  turbopack: {
    // Pin the workspace root to the repository, so the shared package in packages/ is inside it. Without
    // it, Next walks up looking for lockfiles and warns about any it finds above the repo. (After changing
    // root, delete .next: a stale Turbopack cache from the old root breaks prerendering with "useContext of null".)
    root: path.join(__dirname, ".."),
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

// Error reports (lib/sentry.ts): uploads source maps to flagon-io/riffover-web when SENTRY_AUTH_TOKEN is set (Vercel),
// so production stack traces read as the source; without it the build carries on and only the upload is skipped.
export default withSentryConfig(nextConfig, {
  org: "flagon-io",
  project: "riffover-web",
  authToken: process.env.SENTRY_AUTH_TOKEN,
  widenClientFileUpload: true,
  silent: !process.env.CI,
  telemetry: false,
});
