import * as Sentry from "@sentry/nextjs";

/** Starts the site's error reports on the server (lib/sentry.ts). */
export async function register() {
  if (process.env.NEXT_RUNTIME === "nodejs") {
    await import("./sentry.server.config");
  }

  if (process.env.NEXT_RUNTIME === "edge") {
    await import("./sentry.edge.config");
  }
}

// Errors from Server Components, route handlers and the proxy.
export const onRequestError = Sentry.captureRequestError;
