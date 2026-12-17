import { test, expect } from "@playwright/test";

test.describe("reference data", () => {
  test("page loads spirits, adversaries and scenarios", async ({ page }) => {
    await page.goto("/");

    await expect(page.getByRole("heading", { name: "Spirit Island Tracker" })).toBeVisible();
    const spirits = page.getByTestId("spirit-list");
    await expect(spirits.getByRole("heading", { name: "Base Game" })).toBeVisible();
    await expect(spirits.getByRole("checkbox", { name: "Thunderspeaker" })).toBeVisible();

    await expect(page.getByTestId("adversary").locator("option", { hasText: "England" })).toHaveCount(1);
    await expect(page.getByTestId("scenario").locator("option", { hasText: "Blitz" })).toHaveCount(1);
  });

  test("spirit filter narrows the list", async ({ page }) => {
    await page.goto("/");
    const spirits = page.getByTestId("spirit-list");
    await expect(spirits.getByRole("checkbox", { name: "Thunderspeaker" })).toBeVisible();

    await page.getByTestId("spirit-filter").fill("thunder");

    await expect(spirits.getByRole("checkbox", { name: "Thunderspeaker" })).toBeVisible();
    await expect(spirits.getByRole("checkbox", { name: "River Surges in Sunlight" })).toBeHidden();
    await expect(spirits.getByRole("heading", { name: "Jagged Earth" })).toBeHidden();
  });

  test("adversary level is only enabled once an adversary is picked", async ({ page }) => {
    await page.goto("/");
    const level = page.getByTestId("adversary-level");
    await expect(level).toBeDisabled();

    await page.getByTestId("adversary").selectOption({ label: "Sweden" });

    await expect(level).toBeEnabled();
  });
});
