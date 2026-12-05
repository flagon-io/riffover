import { defineConfig, devices } from "@playwright/test";

/**
 * Accessibility checks (e2e/a11y.spec.ts): axe-core on desktop and phone sizes. CI installs Playwright's
 * Chromium; locally it uses the Chrome you already have.
 *
 * - CI, or locally with DATABASE_URL set: starts the production build (`npm run build` first) on A11Y_PORT.
 * - Locally against a server you already run: `A11Y_BASE_URL=http://localhost:3000 npm run test:a11y`.
 */
const port = Number(process.env.A11Y_PORT ?? 3200);
const external = process.env.A11Y_BASE_URL;

export default defineConfig({
  testDir: "e2e",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never", outputFolder: "playwright-report" }]] : "list",
  use: {
    baseURL: external ?? `http://localhost:${port}`,
    trace: "retain-on-failure",
    ...(process.env.CI ? {} : { channel: "chrome" }),
  },
  projects: [
    {
      name: "desktop",
      use: {
        ...devices["Desktop Chrome"],
        ...(process.env.CI ? {} : { channel: "chrome" }),
      },
    },
    {
      name: "phone",
      use: {
        ...devices["Pixel 7"],
        ...(process.env.CI ? {} : { channel: "chrome" }),
      },
    },
  ],
  webServer: external
    ? undefined
    : {
        command: `npx next start -p ${port}`,
        url: `http://localhost:${port}`,
        reuseExistingServer: !process.env.CI,
        timeout: 120_000,
        env: {
          EMAIL_DRIVER: "console",
          STORAGE_DRIVER: "local",
          BETTER_AUTH_URL: `http://localhost:${port}`,
          BETTER_AUTH_SECRET: process.env.BETTER_AUTH_SECRET ?? "a11y-check-secret-a11y-check-secret-0123",
        },
      },
});
