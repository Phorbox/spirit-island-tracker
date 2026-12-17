import { test, expect } from "@playwright/test";
import { getStats, totalGames, uniqueNote } from "./helpers";

test.describe("logging a game", () => {
  test("a logged game shows in recent games and flows through Kafka into the stats", async ({ page, request }) => {
    const before = await totalGames(request);
    const note = uniqueNote("e2e victory");

    await page.goto("/");
    await page.getByTestId("player-count").selectOption("2");
    await page.getByRole("checkbox", { name: "Thunderspeaker" }).check();
    await page.getByRole("checkbox", { name: "Vital Strength of the Earth" }).check();
    await page.getByTestId("adversary").selectOption({ label: "Sweden" });
    await page.getByTestId("adversary-level").selectOption("4");
    await page.getByTestId("outcome-victory").check();
    await page.getByTestId("score").fill("41");
    await page.getByTestId("notes").fill(note);
    await page.getByTestId("submit-game").click();

    await expect(page.getByTestId("form-message")).toHaveText("Game saved.");

    const row = page.getByTestId("game-row").filter({ hasText: note });
    await expect(row).toHaveCount(1);
    await expect(row).toContainText("Thunderspeaker");
    await expect(row).toContainText("Sweden 4");
    await expect(row).toContainText("Victory");

    // The stats service catches up asynchronously; the page refreshes and Playwright waits.
    await expect(page.getByTestId("stat-total").locator(".value")).toHaveText(String(before + 1));
    await expect(page.getByTestId("stats-by-adversary")).toContainText("Sweden");
    await expect(page.getByTestId("stats-by-spirit")).toContainText("Thunderspeaker");
  });

  test("the stats API agrees with the page", async ({ page, request }) => {
    await page.goto("/");
    const stats = await getStats(request);
    await expect(page.getByTestId("stat-total").locator(".value")).toHaveText(String(stats.summary.totalGames));
  });

  test("a game without spirits is rejected with a clear message", async ({ page, request }) => {
    const before = await totalGames(request);

    await page.goto("/");
    await page.getByTestId("notes").fill(uniqueNote("e2e invalid"));
    await page.getByTestId("submit-game").click();

    await expect(page.getByTestId("form-message")).toContainText("Pick at least one spirit.");
    expect(await totalGames(request)).toBe(before);
  });
});
