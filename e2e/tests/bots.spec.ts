import type { APIRequestContext } from "@playwright/test";
import { test, expect } from "./fixtures";

const baseUrl = process.env.BASE_URL ?? "http://localhost:8080";
const isLocal = /\/\/(localhost|127\.0\.0\.1|host\.docker\.internal)(:|\/|$)/.test(baseUrl);

// Uploads are accepted (202) and reach the Bot lab through Kafka a moment later: wait for the run.
async function uploadRun(request: APIRequestContext, data: object): Promise<{ id: number; run: any }> {
  const res = await request.post("/api/bots/runs", { data });
  expect(res.status()).toBe(202);
  const { runKey } = await res.json();
  let run: any = null;
  await expect.poll(async () => {
    const r = await request.get(`/api/bots/runs/key/${runKey}`);
    run = r.ok() ? await r.json() : null;
    return run?.run.games ?? 0;
  }, { timeout: 15_000 }).toBe((data as any).games.length);
  return { id: run.run.id, run };
}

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

  test("live reports are validated", async ({ request }) => {
    const settings = await (await request.get("/api/settings")).json();
    const res = await request.put("/api/bots/live/bad key", { data: { status: "paused" } });
    expect(res.status()).toBe(settings.writeKeyRequired ? 401 : 400);
  });

  // Writes data, so only against a local stack.
  test("a running bot shows in Live now and updates", async ({ page, request }) => {
    test.skip(!isLocal, "only reports to a local stack");
    const settings = await (await request.get("/api/settings")).json();
    test.skip(settings.writeKeyRequired, "local stack has a write key");

    const key = `e2e-${Date.now()}`;
    const label = `E2E worker ${key.slice(4)}`;   // unique: earlier runs stay listed for an hour
    const report = (attempts: number) => request.put(`/api/bots/live/${key}-w0`, {
      data: {
        sessionKey: key, label, status: "running", startedAt: new Date().toISOString(),
        state: {
          bot: "random-rewind", botTitle: "E2E rewind", botVersion: "v1", spirits: ["RiverSurgesInSunlight"], boards: ["A"], seed: 1,
          attempts, losses: attempts, ratePerSec: 9.5, depth: 2, best: { turns: 6, fear: 8, blight: 9 },
          last: { result: "LoseTooMuchBlight", turns: 5, fear: 2, rewoundToTurn: 4, rewoundToChoice: 37 },
          recent: [{ t: 5, f: 1 }, { t: 6, f: 8 }],
        },
      },
    });
    expect((await report(10)).status()).toBe(204);

    await page.goto("/bots");
    const worker = page.getByTestId("live-worker").filter({ hasText: label });
    await expect(worker).toContainText("10");
    await expect(worker).toContainText("rewound to turn 4");

    expect((await report(4321)).status()).toBe(204);
    await expect(worker).toContainText("4,321", { timeout: 10_000 });
  });

  test("Live now is pushed as server-sent events", async ({ request }) => {
    // The stream never ends, so read just the first event.
    const res = await fetch(`${baseUrl}/api/bots/live/stream?minutes=5`);
    expect(res.headers.get("content-type")).toContain("text/event-stream");
    const reader = res.body!.getReader();
    let text = "";
    while (!text.includes("\n\n")) text += new TextDecoder().decode((await reader.read()).value);
    await reader.cancel();
    expect(text.startsWith("data: ")).toBeTruthy();
    expect(Array.isArray(JSON.parse(text.slice(6).trim()))).toBeTruthy();
    expect((await request.get("/api/bots/live?minutes=5")).ok()).toBeTruthy();
  });

  // Writes data, so only against a local stack.
  test("a spirit matrix shard shows its progress in Live now", async ({ page, request }) => {
    test.skip(!isLocal, "only reports to a local stack");
    const settings = await (await request.get("/api/settings")).json();
    test.skip(settings.writeKeyRequired, "local stack has a write key");

    const key = `e2e-matrix-${Date.now()}`;
    const label = `E2E shard ${key.slice(11)}`;
    const res = await request.put(`/api/bots/live/${key}-s0`, {
      data: {
        sessionKey: key, label, status: "running", startedAt: new Date().toISOString(),
        state: {
          kind: "matrix", bot: "random", botTitle: "E2E matrix", botVersion: "v1", boards: ["A"], seed: 1, gamesPerCombo: 20,
          totalCombos: 50, combos: 10, combosDone: 3, games: 67, wins: 0, unfinished: 1,
          current: { spirit: "ShadowsFlickerLikeFlame", aspect: "Madness", game: 7, games: 20 },
          recent: [{ spirit: "RiverSurgesInSunlight", aspect: "Haven", games: 20, wins: 0, turns: 4.2, fear: 1.5, unfinished: 0 }],
        },
      },
    });
    expect(res.status()).toBe(204);

    await page.goto("/bots");
    const worker = page.getByTestId("live-worker").filter({ hasText: label });
    await expect(worker).toContainText("Playing Shadows Flicker Like Flame (Madness), game 7 of 20");
    await expect(worker).toContainText("River Surges In Sunlight (Haven)");
    await expect(worker).toContainText("3 of 10");
  });

  // Writes data, so only against a local stack.
  test("a run for an aspect shows the aspect", async ({ page, request }) => {
    test.skip(!isLocal, "only uploads to a local stack");
    const settings = await (await request.get("/api/settings")).json();
    test.skip(settings.writeKeyRequired, "local stack has a write key");

    const { id, run } = await uploadRun(request, {
      bot: "e2e", botVersion: `a${Date.now()}`, spirits: ["RiverSurgesInSunlight"], aspect: "Haven", boards: ["A"],
      incompleteGames: 0, games: [game(1, "LoseTooMuchBlight")],
    });
    expect(run.run.aspect).toBe("Haven");
    expect((await (await request.get(`/api/bots/runs/${id}`)).json()).run.aspect).toBe("Haven");

    await page.goto("/bots");
    await page.getByTestId("bot-filter").selectOption("e2e");
    await expect(page.locator(`[data-testid="bot-run-row"][data-run="${id}"]`)).toContainText("River Surges In Sunlight (Haven)");
  });

  // Writes data, so only against a local stack.
  test("an uploaded run shows up with its games", async ({ page, request }) => {
    test.skip(!isLocal, "only uploads to a local stack");
    const settings = await (await request.get("/api/settings")).json();
    test.skip(settings.writeKeyRequired, "local stack has a write key");

    const { id, run } = await uploadRun(request, {
      bot: "e2e", botVersion: `t${Date.now()}`, spirits: ["RiverSurgesInSunlight"], boards: ["A"],
      incompleteGames: 1, games: [game(1, "LoseTooMuchBlight"), game(2, "WinFearVictory")],
    });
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
