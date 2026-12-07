/**
 * Error reports for the website go to Sentry (flagon-io/riffover-web); the game reports to its own project
 * (game/src/Platform/CrashReports.cs). Shared by instrumentation-client.ts, sentry.server.config.ts and
 * sentry.edge.config.ts.
 *
 * A DSN only lets a client send events, so it can sit in the bundle, as Sentry intends; NEXT_PUBLIC_SENTRY_DSN
 * overrides it. Reports go out from deployed builds only (Vercel production and previews), or locally with
 * NEXT_PUBLIC_SENTRY_DSN set, so `next dev` doesn't fill the project.
 *
 * What's sent stays small: no user info (no account id, email, or IP: the project also scrubs IPs), replays only
 * of sessions that hit an error, with every text and input masked, and feedback only when a visitor writes it.
 */
export const sentryDsn =
  process.env.NEXT_PUBLIC_SENTRY_DSN || "https://a9bfb5a7cab73acb5e049abb14fb96bc@o4511770525696000.ingest.us.sentry.io/4512562946048000";

/** production | preview on Vercel, "local" anywhere else. */
export const sentryEnvironment = process.env.NEXT_PUBLIC_VERCEL_ENV || process.env.VERCEL_ENV || "local";

export const sentryEnabled = sentryEnvironment !== "local" || !!process.env.NEXT_PUBLIC_SENTRY_DSN;

/** Every trace locally (to see one), a tenth in production. */
export const sentryTracesSampleRate = sentryEnvironment === "production" ? 0.1 : 1.0;

/** The commit Vercel built, so issues point at the deploy that brought them. */
export const sentryRelease = process.env.NEXT_PUBLIC_VERCEL_GIT_COMMIT_SHA || process.env.VERCEL_GIT_COMMIT_SHA || undefined;

export const sentryDataCollection = { userInfo: false } as const;
