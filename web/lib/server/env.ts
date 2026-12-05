/**
 * Server configuration, all from environment variables (documented in web/.env.example). Read lazily, at
 * the first request that needs them, so `next build` works without any of them set.
 */

const isProd = () => process.env.NODE_ENV === "production";

function optional(name: string): string | undefined {
  const v = process.env[name]?.trim();
  return v ? v : undefined;
}

function required(name: string, devFallback?: string): string {
  const v = optional(name);
  if (v) return v;
  if (!isProd() && devFallback !== undefined) return devFallback;
  throw new Error(`${name} is not set. See web/.env.example.`);
}

export const env = {
  isProd,
  /** Postgres connection string (Neon or any Postgres). Unset outside production: a local PGlite database. */
  databaseUrl: () => optional("DATABASE_URL"),
  /** Where the local PGlite database lives when DATABASE_URL is unset. "memory://" keeps it in memory (tests). */
  pgliteDir: () => optional("PGLITE_DIR") ?? ".data/pglite",
  authSecret: () => required("BETTER_AUTH_SECRET", "dev-only-secret-not-for-production-0123456789"),
  /** The site's public origin, e.g. https://www.riffover.com. Unset: taken from each request. */
  authUrl: () => optional("BETTER_AUTH_URL"),
  trustedOrigins: () =>
    (optional("BETTER_AUTH_TRUSTED_ORIGINS") ?? "")
      .split(",")
      .map((s) => s.trim())
      .filter(Boolean),

  email: {
    /**
     * "resend" sends through Resend's HTTP API (the default when RESEND_API_KEY is set); "console" logs each
     * message to the server console (the default in development); "none" sends nothing (the default in
     * production without a provider). With "none", sign-up skips email verification and password reset by
     * email is switched off.
     */
    driver: (): "none" | "console" | "resend" => {
      const v = optional("EMAIL_DRIVER");
      if (v === "none" || v === "console" || v === "resend") return v;
      if (optional("RESEND_API_KEY")) return "resend";
      return isProd() ? "none" : "console";
    },
    from: () => required("EMAIL_FROM", "Riffover <no-reply@localhost>"),
    resendApiKey: () => required("RESEND_API_KEY"),
  },

  storage: {
    /**
     * "s3" for any S3-compatible bucket (R2 included; the default when S3_ENDPOINT is set); "local" keeps
     * files on disk under STORAGE_LOCAL_DIR (development only).
     */
    driver: (): "s3" | "local" => {
      const v = optional("STORAGE_DRIVER");
      if (v === "s3" || v === "local") return v;
      return optional("S3_ENDPOINT") || isProd() ? "s3" : "local";
    },
    localDir: () => optional("STORAGE_LOCAL_DIR") ?? ".data/storage",
    endpoint: () => required("S3_ENDPOINT"),
    region: () => optional("S3_REGION") ?? "auto",
    bucket: () => required("S3_BUCKET"),
    accessKeyId: () => required("S3_ACCESS_KEY_ID"),
    secretAccessKey: () => required("S3_SECRET_ACCESS_KEY"),
  },
  /**
   * Hook for later: a public origin that serves approved marketplace files (a CDN in front of a public copy).
   * Unset (today): the bucket is private and every download goes through a short-lived presigned URL.
   */
  publicContentBaseUrl: () => optional("PUBLIC_CONTENT_BASE_URL")?.replace(/\/+$/, ""),
};
