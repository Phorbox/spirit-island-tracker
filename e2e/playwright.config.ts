import { defineConfig, devices } from "@playwright/test";

// Runs against an already-running stack (docker compose up, or the k3s deployment later).
// Point it elsewhere with BASE_URL=https://... npx playwright test
export default defineConfig({
  testDir: "./tests",
  // The tests share one database and check totals, so run them one at a time.
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  forbidOnly: !!process.env.CI,
  // Stats are eventually consistent (API → outbox → Kafka → stats service), so allow time.
  expect: { timeout: 10_000 },
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: process.env.BASE_URL ?? "http://localhost:8080",
    // Write-protected deployments: API calls in tests act as the owner (see tests/fixtures.ts).
    extraHTTPHeaders: process.env.WRITE_KEY ? { "X-Write-Key": process.env.WRITE_KEY } : undefined,
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"] } }],
});
