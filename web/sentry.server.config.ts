import * as Sentry from "@sentry/nextjs";
import { sentryDataCollection, sentryDsn, sentryEnabled, sentryEnvironment, sentryRelease, sentryTracesSampleRate } from "@/lib/sentry";

// The server's half of the site's error reports (lib/sentry.ts), loaded by instrumentation.ts. It also serves the
// browser's tunnel.
Sentry.init({
  dsn: sentryDsn,
  enabled: sentryEnabled,
  environment: sentryEnvironment,
  release: sentryRelease,
  tracesSampleRate: sentryTracesSampleRate,
  dataCollection: sentryDataCollection,
  integrations: [Sentry.serveTunnelIntegration()],
});
