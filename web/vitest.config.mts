import { defineConfig } from "vitest/config";

export default defineConfig({
  resolve: { alias: { "@": import.meta.dirname } },
  test: {
    environment: "node",
    include: ["tests/**/*.test.ts"],
    testTimeout: 30_000,
    hookTimeout: 60_000,
    env: {
      NODE_ENV: "test",
      PGLITE_DIR: "memory://",
      EMAIL_DRIVER: "console",
      STORAGE_DRIVER: "local",
      BETTER_AUTH_URL: "http://localhost:3100",
      BETTER_AUTH_SECRET: "test-secret-test-secret-test-secret-0123",
      RIFFOVER_DISABLE_RATE_LIMIT: "1",
    },
  },
});
