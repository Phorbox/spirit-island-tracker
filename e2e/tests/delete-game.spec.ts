import { test, expect } from "@playwright/test";
import { createGameViaApi, totalGames, uniqueNote } from "./helpers";

test("deleting a game removes it and updates the stats", async ({ page, request }) => {
  const note = uniqueNote("e2e delete");
  const start = await totalGames(request);
  await createGameViaApi(request, note);
  // Wait for the GameLogged event to reach the stats service before taking the baseline.
  await expect.poll(() => totalGames(request)).toBe(start + 1);

  await page.goto("/");
  const row = page.getByTestId("game-row").filter({ hasText: note });
  await expect(row).toHaveCount(1);
  const before = start + 1;

  page.once("dialog", (dialog) => dialog.accept());
  await row.getByRole("button", { name: /Delete game/ }).click();

  await expect(row).toHaveCount(0);
  await expect.poll(() => totalGames(request)).toBe(before - 1);
  await expect(page.getByTestId("stat-total").locator(".value")).toHaveText(String(before - 1));
});
