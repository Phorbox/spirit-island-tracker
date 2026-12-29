import { test, expect } from "./fixtures";

const baseUrl = process.env.BASE_URL ?? "http://localhost:8080";
const isLocal = /\/\/(localhost|127\.0\.0\.1|host\.docker\.internal)(:|\/|$)/.test(baseUrl);

test.describe("load demo page", () => {
  test("is linked from the tracker and shows the dashboard", async ({ page }) => {
    await page.goto("/");
    await page.getByTestId("demo-link").click();
    await expect(page).toHaveURL(/\/demo(\.html)?$/);

    await expect(page.getByRole("heading", { name: "Watch this site scale" })).toBeVisible();
    await expect(page.getByTestId("run-state")).toHaveText(/Idle|Running|Finished/);
    await expect(page.getByTestId("phases").locator(".phase")).toHaveCount(3);
    await expect(page.getByRole("heading", { name: "How it's built" })).toBeVisible();
  });

  test("status API describes the run and the cluster", async ({ request }) => {
    const res = await request.get("/api/demo/status");
    expect(res.ok()).toBeTruthy();
    const status = await res.json();

    expect(["idle", "running", "cooldown"]).toContain(status.run.state);
    expect(status.run.phases.map((p: { name: string }) => p.name)).toEqual(["Warm-up", "Ramp", "Peak"]);
    expect(typeof status.cluster.available).toBe("boolean");
    if (status.cluster.available) {
      expect(status.cluster.pods.length).toBeGreaterThan(0);
      expect(status.cluster.autoscaler.maxReplicas).toBeGreaterThan(1);
    }
  });

  test("the CPU work endpoint isn't reachable on the public port", async ({ request }) => {
    expect((await request.get("/internal/work")).status()).toBe(404);
  });

  // Starts a real 3-minute run, so only against a local stack, never the public site.
  test("starting a test sends traffic to the API", async ({ page, request }) => {
    test.skip(!isLocal, "only starts load against a local stack");

    await page.goto("/demo");
    const start = page.getByTestId("start-load");
    await expect(page.getByTestId("run-state")).toHaveText(/Idle|Running|Finished/);
    if (await start.isEnabled()) await start.click();

    await expect(page.getByTestId("run-state")).toContainText("Running");
    await expect(start).toBeDisabled();
    await expect
      .poll(async () => (await (await request.get("/api/demo/status")).json()).traffic.rps, { timeout: 30_000 })
      .toBeGreaterThan(0);

    const again = await request.post("/api/demo/runs");
    expect(again.status()).toBe(409);
  });
});
