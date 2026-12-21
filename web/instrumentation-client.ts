import * as Sentry from "@sentry/nextjs";
import { sentryDataCollection, sentryDsn, sentryEnabled, sentryEnvironment, sentryRelease, sentryTracesSampleRate } from "@/lib/sentry";

// The browser's half of the site's error reports (lib/sentry.ts). Events go through the site's own tunnel, so ad
// blockers don't drop them.

/**
 * Whether the browser's translator has rewritten the page. Edge and Chrome wrap text in <font> tags and change
 * <html lang>, often before React hydrates, so React reports a hydration mismatch that isn't ours: the site always
 * renders lang="en" and never renders <font>.
 */
const translated = () => document.documentElement.lang !== "en" || document.querySelector("font") !== null;

const hydrationError = /hydrat/i;

Sentry.init({
  dsn: sentryDsn,
  enabled: sentryEnabled,
  environment: sentryEnvironment,
  release: sentryRelease,
  tunnel: true,
  tracesSampleRate: sentryTracesSampleRate,
  dataCollection: sentryDataCollection,
  beforeSend: (event) =>
    translated() && event.exception?.values?.some((e) => hydrationError.test(e.value ?? "")) ? null : event,
  // Replays only of sessions that hit an error, text and inputs masked (the defaults, said out loud).
  replaysSessionSampleRate: 0,
  replaysOnErrorSampleRate: 1.0,
  integrations: [
    Sentry.replayIntegration({
      maskAllText: true,
      maskAllInputs: true,
      blockAllMedia: true,
      // Sentry opens a "Hydration Error" issue from this breadcrumb; on a translated page it's the translator's doing.
      beforeAddRecordingEvent: (event) =>
        event.data.tag === "breadcrumb" && event.data.payload.category === "replay.hydrate-error" && translated()
          ? null
          : event,
    }),
    // No floating button: "Report a bug" in the footer opens the form (components/ReportBug.tsx).
    Sentry.feedbackIntegration({
      autoInject: false,
      colorScheme: "dark",
      showBranding: false,
      showName: false,
      isEmailRequired: false,
      enableScreenshot: true,
      formTitle: "Report a bug",
      submitButtonLabel: "Send report",
      messagePlaceholder: "What happened, and what did you expect instead?",
      emailLabel: "Email (optional, if you'd like a reply)",
      successMessageText: "Thanks! We'll take a look.",
      themeDark: {
        background: "#06040a",
        foreground: "#f2f0ec",
        accentBackground: "#ffb22e",
        accentForeground: "#06040a",
        successColor: "#ffc85c",
        border: "1px solid rgba(255,255,255,0.12)",
      },
    }),
  ],
});

export const onRouterTransitionStart = Sentry.captureRouterTransitionStart;
