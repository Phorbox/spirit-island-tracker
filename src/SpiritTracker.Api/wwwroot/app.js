"use strict";

const $ = (sel) => document.querySelector(sel);
const form = $("#game-form");
const message = $("#form-message");

// Build DOM nodes without innerHTML so user text (notes) can never inject markup.
function el(tag, attrs = {}, ...children) {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (key === "class") node.className = value;
    else if (key === "dataset") Object.assign(node.dataset, value);
    else node.setAttribute(key, value);
  }
  for (const child of children.flat()) {
    if (child !== null && child !== undefined) node.append(child);
  }
  return node;
}

const WRITE_KEY = "spiritTracker.writeKey";

async function api(path, options = {}, retried = false) {
  const headers = { "Content-Type": "application/json" };
  const key = localStorage.getItem(WRITE_KEY);
  if (key) headers["X-Write-Key"] = key;
  const response = await fetch(path, { ...options, headers });

  // A public deployment is read-only for visitors; the owner enters the write key once.
  if (response.status === 401 && !retried) {
    const entered = window.prompt("This tracker is read-only for visitors. Enter the write key to save changes:");
    if (entered) {
      localStorage.setItem(WRITE_KEY, entered.trim());
      return api(path, options, true);
    }
  }
  if (response.status === 401) localStorage.removeItem(WRITE_KEY);

  if (response.status === 204) return null;
  const body = await response.json().catch(() => null);
  if (!response.ok) {
    const details = body?.errors ? Object.values(body.errors).flat().join(" ") : body?.detail;
    throw new Error(details || `Request failed (${response.status})`);
  }
  return body;
}

const pct = (rate) => `${Math.round(rate * 100)}%`;

function groupByExpansion(items) {
  const groups = new Map();
  for (const item of items) {
    if (!groups.has(item.expansion)) groups.set(item.expansion, []);
    groups.get(item.expansion).push(item);
  }
  return groups;
}

function fillSelect(select, items) {
  for (const [expansion, group] of groupByExpansion(items)) {
    select.append(el("optgroup", { label: expansion },
      group.map((i) => el("option", { value: i.id }, i.name))));
  }
}

function renderSpiritPicker(spirits) {
  const list = $("#spirit-list");
  list.replaceChildren(...[...groupByExpansion(spirits)].map(([expansion, group]) =>
    el("div", { class: "spirit-group" },
      el("h4", {}, expansion),
      el("div", { class: "options" }, group.map((s) =>
        el("label", { dataset: { name: s.name.toLowerCase() } },
          el("input", { type: "checkbox", name: "spiritIds", value: s.id, "data-testid": `spirit-${s.id}` }),
          s.name))))));
}

function updateSpiritCount() {
  const n = form.querySelectorAll("input[name=spiritIds]:checked").length;
  $("#spirit-count").textContent = `(${n} picked)`;
}

$("#spirit-filter").addEventListener("input", (e) => {
  const q = e.target.value.trim().toLowerCase();
  for (const label of document.querySelectorAll("#spirit-list label")) {
    label.hidden = q !== "" && !label.dataset.name.includes(q);
  }
  for (const group of document.querySelectorAll(".spirit-group")) {
    group.hidden = [...group.querySelectorAll("label")].every((l) => l.hidden);
  }
});

$("#spirit-list").addEventListener("change", updateSpiritCount);

form.adversaryId.addEventListener("change", () => {
  form.adversaryLevel.disabled = form.adversaryId.value === "";
});

form.addEventListener("submit", async (e) => {
  e.preventDefault();
  const button = form.querySelector("button[type=submit]");
  const numberOrNull = (v) => (v === "" ? null : Number(v));
  const payload = {
    playedOn: form.playedOn.value || null,
    playerCount: Number(form.playerCount.value),
    spiritIds: [...form.querySelectorAll("input[name=spiritIds]:checked")].map((c) => Number(c.value)),
    adversaryId: numberOrNull(form.adversaryId.value),
    adversaryLevel: form.adversaryId.value === "" ? null : Number(form.adversaryLevel.value),
    scenarioId: numberOrNull(form.scenarioId.value),
    outcome: form.outcome.value,
    score: numberOrNull(form.score.value),
    notes: form.notes.value.trim() || null,
  };

  button.disabled = true;
  message.className = "";
  message.textContent = "Saving…";
  try {
    await api("/api/games", { method: "POST", body: JSON.stringify(payload) });
    message.className = "ok";
    message.textContent = "Game saved.";
    form.score.value = "";
    form.notes.value = "";
    await refresh();
  } catch (err) {
    message.className = "error";
    message.textContent = err.message;
  } finally {
    button.disabled = false;
  }
});

function rateCell(rate, wins, games) {
  return el("td", {},
    el("div", { class: "rate", title: `${wins} of ${games} won` },
      el("div", { class: "track" }, el("div", { class: "fill", style: `width:${rate * 100}%` })),
      el("span", { class: "pct" }, pct(rate))));
}

function table(headers, rows, emptyText = "No games logged yet.") {
  if (rows.length === 0) return el("p", { class: "empty" }, emptyText);
  return el("table", {},
    el("thead", {}, el("tr", {}, headers.map(([text, cls]) => el("th", cls ? { class: cls } : {}, text)))),
    el("tbody", {}, rows));
}

function renderStats(stats) {
  const s = stats.summary;
  const tile = (value, label, id) =>
    el("div", { class: "tile", "data-testid": id }, el("div", { class: "value" }, value), el("div", { class: "label" }, label));
  $("#summary").replaceChildren(
    tile(String(s.totalGames), "games played", "stat-total"),
    tile(s.totalGames ? pct(s.winRate) : "–", "win rate", "stat-winrate"),
    tile(s.averageScore ?? "–", "average score", "stat-avgscore"),
    tile(String(s.spiritsPlayed), "spirits tried", "stat-spirits"));

  $("#by-spirit").replaceChildren(table(
    [["Spirit"], ["Games", "num"], ["Win rate"], ["Avg score", "num"]],
    stats.bySpirit.map((r) => el("tr", {},
      el("td", {}, r.spirit), el("td", { class: "num" }, String(r.games)),
      rateCell(r.winRate, r.victories, r.games), el("td", { class: "num" }, r.averageScore ?? "–")))));

  $("#by-adversary").replaceChildren(table(
    [["Adversary"], ["Level", "num"], ["Games", "num"], ["Win rate"]],
    stats.byAdversary.map((r) => el("tr", {},
      el("td", {}, r.adversary), el("td", { class: "num" }, r.level ?? "–"),
      el("td", { class: "num" }, String(r.games)), rateCell(r.winRate, r.victories, r.games)))));

  $("#by-players").replaceChildren(table(
    [["Players"], ["Games", "num"], ["Win rate"]],
    stats.byPlayerCount.map((r) => el("tr", {},
      el("td", {}, String(r.playerCount)), el("td", { class: "num" }, String(r.games)),
      rateCell(r.winRate, r.victories, r.games)))));
}

function renderGames(games) {
  $("#games").replaceChildren(table(
    [["Date"], ["Spirits"], ["Adversary"], ["Scenario"], ["Players", "num"], ["Outcome"], ["Score", "num"], ["Notes"], [""]],
    games.map((g) => el("tr", { "data-testid": "game-row" },
      el("td", {}, g.playedOn),
      el("td", {}, g.spirits.map((s) => s.name).join(", ")),
      el("td", {}, g.adversary ? `${g.adversary.name} ${g.adversaryLevel}` : "–"),
      el("td", {}, g.scenario?.name ?? "–"),
      el("td", { class: "num" }, String(g.playerCount)),
      el("td", {}, el("span", { class: `badge ${g.outcome}` }, g.outcome)),
      el("td", { class: "num" }, g.score ?? "–"),
      el("td", {}, g.notes ?? ""),
      el("td", {}, deleteButton(g))))));
}

function deleteButton(game) {
  const button = el("button", { type: "button", class: "link", "aria-label": `Delete game from ${game.playedOn}` }, "Delete");
  button.addEventListener("click", async () => {
    if (!window.confirm(`Delete the game from ${game.playedOn}?`)) return;
    await api(`/api/games/${game.id}`, { method: "DELETE" });
    await refresh();
  });
  return button;
}

async function refreshStats() {
  try {
    renderStats(await api("/api/stats"));
    $("#stats-status").textContent = "";
  } catch (err) {
    $("#stats-status").textContent = `Stats are unavailable right now (${err.message}).`;
  }
}

// Stats are built asynchronously by the stats service from Kafka events, so they can
// trail a save by a moment. Refresh now, then once more shortly after.
async function refresh() {
  const [games] = await Promise.all([api("/api/games?limit=50"), refreshStats()]);
  renderGames(games);
  setTimeout(refreshStats, 1500);
}

async function init() {
  form.playedOn.value = new Date().toLocaleDateString("en-CA"); // yyyy-mm-dd in local time
  try {
    const [ref, settings] = await Promise.all([api("/api/reference"), api("/api/settings")]);
    if (settings.writeKeyRequired && !localStorage.getItem(WRITE_KEY)) {
      $("#read-only-note").hidden = false;
    }
    renderSpiritPicker(ref.spirits);
    fillSelect(form.adversaryId, ref.adversaries);
    fillSelect(form.scenarioId, ref.scenarios);
    await refresh();
  } catch (err) {
    message.className = "error";
    message.textContent = `Couldn't reach the API: ${err.message}`;
  }
}

init();
