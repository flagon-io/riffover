import * as Sentry from "@sentry/nextjs";
import { sentryDataCollection, sentryDsn, sentryEnabled, sentryEnvironment, sentryRelease, sentryTracesSampleRate } from "@/lib/sentry";

// The edge runtime's error reports (the proxy), loaded by instrumentation.ts. See lib/sentry.ts.
Sentry.init({
  dsn: sentryDsn,
  enabled: sentryEnabled,
  environment: sentryEnvironment,
  release: sentryRelease,
  tracesSampleRate: sentryTracesSampleRate,
  dataCollection: sentryDataCollection,
  integrations: [Sentry.serveTunnelIntegration()],
});
