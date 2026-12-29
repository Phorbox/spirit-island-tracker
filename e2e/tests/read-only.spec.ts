import { test, expect } from "@playwright/test";
import { uniqueNote } from "./helpers";

// For a deployment with WriteProtection:Key set (the public homelab site). Run with
//   BASE_URL=https://your-site WRITE_KEY=... npx playwright test read-only
// The local Compose stack has no key, so these only run when WRITE_KEY is given.
test.describe("public read-only mode", () => {
  test.skip(!process.env.WRITE_KEY, "set WRITE_KEY to test a write-protected deployment");
  // Act as a visitor: drop the owner's key header that playwright.config.ts adds.
  test.use({ extraHTTPHeaders: {} });

  test("visitors can't save, and the owner can after entering the key", async ({ page, request }) => {
    const denied = await request.post("/api/games", { data: {} });
    expect(denied.status()).toBe(401);

    await page.goto("/");
    await expect(page.getByTestId("read-only-note")).toBeVisible();

    const note = uniqueNote("e2e owner");
    await page.getByTestId("player-count").selectOption("1");
    await page.getByRole("checkbox", { name: "Thunderspeaker" }).check();
    await page.getByTestId("notes").fill(note);
    page.once("dialog", (dialog) => dialog.accept(process.env.WRITE_KEY));
    await page.getByTestId("submit-game").click();

    await expect(page.getByTestId("form-message")).toHaveText("Game saved.");
    const row = page.getByTestId("game-row").filter({ hasText: note });
    await expect(row).toHaveCount(1);

    // Clean up so the public stats aren't polluted by test runs.
    page.once("dialog", (dialog) => dialog.accept());
    await row.getByRole("button", { name: /Delete game/ }).click();
    await expect(row).toHaveCount(0);
  });
});
