import { APIRequestContext, expect } from "@playwright/test";

export type Stats = {
  summary: { totalGames: number; victories: number };
  bySpirit: { spirit: string; games: number }[];
};

export async function getStats(request: APIRequestContext): Promise<Stats> {
  const response = await request.get("/api/stats");
  expect(response.ok(), "stats service should be up").toBeTruthy();
  return response.json();
}

export async function totalGames(request: APIRequestContext): Promise<number> {
  return (await getStats(request)).summary.totalGames;
}

export async function spiritId(request: APIRequestContext, name: string): Promise<number> {
  const reference = await (await request.get("/api/reference")).json();
  const spirit = reference.spirits.find((s: { name: string }) => s.name === name);
  if (!spirit) throw new Error(`No spirit called ${name}`);
  return spirit.id;
}

/** A note no other run will have, so tests can find their own rows in a shared database. */
export const uniqueNote = (label: string) => `${label} ${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;

export async function createGameViaApi(request: APIRequestContext, notes: string) {
  const response = await request.post("/api/games", {
    data: {
      playedOn: new Date().toISOString().slice(0, 10),
      playerCount: 1,
      spiritIds: [await spiritId(request, "River Surges in Sunlight")],
      outcome: "Defeat",
      score: 12,
      notes,
    },
  });
  expect(response.status()).toBe(201);
  return response.json();
}
