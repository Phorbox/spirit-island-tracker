import { test, expect } from "./fixtures";

const baseUrl = process.env.BASE_URL ?? "http://localhost:8080";
const isLocal = /\/\/(localhost|127\.0\.0\.1|host\.docker\.internal)(:|\/|$)/.test(baseUrl);

const game = (seed: number, result: string) => ({
  seed, result, turns: 4, decisions: 60, durationMs: 90,
  fearGenerated: 3, fearCardsEarned: 0, terrorLevel: 1, invaderStage: 2,
  blightOnIsland: 7, blightCardFlipped: true, explorers: 6, towns: 4, cities: 2, dahan: 3,
  timeline: [{ turn: 1, fear: 1, blight: 2 }, { turn: 2, fear: 3, blight: 7 }],
});

test.describe("bot lab page", () => {
  test("is linked from the tracker and shows the overview", async ({ page }) => {
    await page.goto("/");
    await page.getByTestId("bots-link").click();
    await expect(page).toHaveURL(/\/bots(\.html)?$/);
    await expect(page.getByRole("heading", { name: "Bot lab" })).toBeVisible();
    await expect(page.getByTestId("bots-status")).not.toHaveText("Loading…");
  });

  test("summary API has totals and breakdowns", async ({ request }) => {
    const res = await request.get("/api/bots/summary");
    expect(res.ok()).toBeTruthy();
    const s = await res.json();
    expect(typeof s.totals.games).toBe("number");
    for (const key of ["runs", "results", "byBot", "bySpirits", "byAdversary"]) expect(Array.isArray(s[key])).toBeTruthy();
  });

  test("uploads are validated", async ({ request }) => {
    const settings = await (await request.get("/api/settings")).json();
    const res = await request.post("/api/bots/runs", { data: { bot: "bad name!", games: [] } });
    expect(res.status()).toBe(settings.writeKeyRequired ? 401 : 400);
  });

  // Writes data, so only against a local stack.
  test("an uploaded run shows up with its games", async ({ page, request }) => {
    test.skip(!isLocal, "only uploads to a local stack");
    const settings = await (await request.get("/api/settings")).json();
    test.skip(settings.writeKeyRequired, "local stack has a write key");

    const res = await request.post("/api/bots/runs", {
      data: {
        bot: "e2e", botVersion: `t${Date.now()}`, spirits: ["RiverSurgesInSunlight"], boards: ["A"],
        incompleteGames: 1, games: [game(1, "LoseTooMuchBlight"), game(2, "WinFearVictory")],
      },
    });
    expect(res.status()).toBe(201);
    const { id } = await res.json();

    const run = await (await request.get(`/api/bots/runs/${id}`)).json();
    expect(run.run.games).toBe(2);
    expect(run.run.wins).toBe(1);
    expect(run.run.incompleteGames).toBe(1);
    expect(run.games[0].timeline).toHaveLength(2);

    await page.goto("/bots");
    await page.getByTestId("bot-filter").selectOption("e2e");
    const row = page.locator(`[data-testid="bot-run-row"][data-run="${id}"]`);
    await expect(row).toBeVisible();
    await row.click();
    await expect(page.getByTestId("run-detail")).toContainText("WinFearVictory");
  });
});
