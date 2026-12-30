"use strict";

// The /bots page: bot runs from /api/bots/summary, drawn with plain DOM and SVG.

const $ = (id) => document.getElementById(id);
const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const pct = (r) => (r == null ? "–" : `${(r * 100).toFixed(r > 0 && r < 0.1 ? 1 : 0)}%`);
const num = (n, d = 1) => (n == null ? "–" : Number(n).toFixed(d));
const spiritName = (id) => id.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/\bS\b/g, "s");
const setupLabel = (r) =>
  `${r.spirits.split(",").map(spiritName).join(" + ")} · board ${r.boards}` +
  (r.adversary ? ` · ${spiritName(r.adversary)} ${r.adversaryLevel ?? 0}` : "");

let summary = null;

async function load() {
  try {
    const res = await fetch("/api/bots/summary?runs=200", { cache: "no-store" });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    summary = await res.json();
    fillFilter();
    render();
  } catch (err) {
    $("status").textContent = `Couldn't load bot stats: ${err.message}`;
  }
}

function fillFilter() {
  const bots = [...new Set(summary.runs.map((r) => r.bot))].sort();
  const select = $("bot-filter");
  const current = select.value;
  select.innerHTML = `<option value="">All bots</option>` + bots.map((b) => `<option>${esc(b)}</option>`).join("");
  select.value = bots.includes(current) ? current : "";
}

$("bot-filter").addEventListener("change", render);
$("close-detail").addEventListener("click", () => { $("run-detail").hidden = true; });

function render() {
  const bot = $("bot-filter").value;
  const runs = summary.runs.filter((r) => !bot || r.bot === bot);

  if (summary.totals.games === 0) {
    $("status").textContent = "No bot games yet. The first run appears here once the headless runner uploads it.";
  } else {
    const t = summary.totals;
    $("status").textContent = bot
      ? `Showing ${bot}. "How games end" and the breakdowns cover all bots.`
      : `${t.games.toLocaleString()} games across ${t.runs} runs` +
        (t.incompleteGames ? ` (plus ${t.incompleteGames} the runner couldn't finish, not counted).` : ".");
  }

  // Tiles from the (possibly filtered) runs, weighting averages by games.
  const games = runs.reduce((s, r) => s + r.games, 0);
  const wins = runs.reduce((s, r) => s + r.wins, 0);
  const avg = (key) => {
    const rs = runs.filter((r) => r[key] != null && r.games > 0);
    const g = rs.reduce((s, r) => s + r.games, 0);
    return g ? rs.reduce((s, r) => s + r[key] * r.games, 0) / g : null;
  };
  $("t-games").textContent = games.toLocaleString();
  $("t-runs").textContent = runs.length;
  $("t-winrate").textContent = games ? pct(wins / games) : "–";
  $("t-turns").textContent = num(avg("avgTurns"));
  $("t-fear").textContent = num(avg("avgFear"));
  $("t-blight").textContent = num(avg("avgBlight"));

  drawProgress($("chart-win"), runs, (r) => r.winRate, { max: 1, format: (v) => `${Math.round(v * 100)}%` });
  drawProgress($("chart-turns"), runs, (r) => r.avgTurns, {});
  drawProgress($("chart-fear"), runs, (r) => r.avgFear, {});

  renderResults();
  $("by-bot").innerHTML = groupTable(summary.byBot, "Bot version");
  $("by-spirits").innerHTML = groupTable(summary.bySpirits.map((g) => ({ ...g, key: g.key.split(",").map(spiritName).join(" + ") })), "Spirits");
  $("by-adversary").innerHTML = groupTable(summary.byAdversary.map((g) => ({ ...g, key: spiritName(g.key) })), "Adversary");
  renderRuns(runs);
}

function drawProgress(svg, runs, value, { max, format = (v) => (+v.toFixed(1)).toString() }) {
  const W = 320, H = 150, L = 34, R = 6, T = 8, B = 18;
  const points = runs.map((r, i) => ({ i, v: value(r), r })).filter((p) => p.v != null);
  if (points.length === 0) {
    svg.innerHTML = `<text class="axis" x="${W / 2}" y="${H / 2}" text-anchor="middle">No runs yet</text>`;
    return;
  }
  const top = max ?? niceMax(Math.max(...points.map((p) => p.v)) * 1.1);
  const n = Math.max(runs.length - 1, 1);
  const x = (i) => L + (i / n) * (W - L - R);
  const y = (v) => H - B - (Math.min(v, top) / top) * (H - T - B);
  const parts = [];
  for (const f of [0, 0.5, 1]) {
    parts.push(`<line class="grid" x1="${L}" x2="${W - R}" y1="${y(top * f)}" y2="${y(top * f)}"/>`);
    parts.push(`<text class="axis" x="${L - 4}" y="${y(top * f) + 3}" text-anchor="end">${format(top * f)}</text>`);
  }
  // Mark where a new bot version starts, so a jump can be tied to a change.
  runs.forEach((r, i) => {
    const prev = runs[i - 1];
    if (prev && (prev.bot !== r.bot || prev.botVersion !== r.botVersion)) {
      parts.push(`<line class="version" x1="${x(i)}" x2="${x(i)}" y1="${T}" y2="${H - B}"/>`);
      const right = x(i) > W * 0.7;
      parts.push(`<text class="version-label" x="${x(i) + (right ? -2 : 2)}" y="${T + 7}" text-anchor="${right ? "end" : "start"}">${esc(r.botVersion)}</text>`);
    }
  });
  parts.push(`<text class="axis" x="${L}" y="${H - 4}">run ${runs[0].id}</text>`);
  parts.push(`<text class="axis" x="${W - R}" y="${H - 4}" text-anchor="end">run ${runs.at(-1).id}</text>`);
  parts.push(`<path class="line" d="${points.map((p, k) => `${k ? "L" : "M"}${x(p.i)},${y(p.v)}`).join("")}"/>`);
  if (points.length <= 60) {
    for (const p of points) parts.push(`<circle class="dot" cx="${x(p.i)}" cy="${y(p.v)}" r="2.2"><title>Run ${p.r.id}: ${format(p.v)}</title></circle>`);
  }
  svg.innerHTML = parts.join("");
}

function niceMax(v) {
  if (!(v > 0)) return 1;
  const pow = 10 ** Math.floor(Math.log10(v));
  for (const s of [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10]) if (s * pow >= v) return s * pow;
  return v;
}

function bars(rows) {
  const total = rows.reduce((s, r) => s + r.games, 0) || 1;
  return `<table><tbody>${rows.map((r) => `<tr>
      <td class="result-name ${r.result.startsWith("Win") ? "win" : "loss"}">${esc(r.result)}</td>
      <td class="num">${r.games.toLocaleString()}</td>
      <td><div class="rate"><div class="track"><div class="fill" style="width:${((r.games / total) * 100).toFixed(1)}%"></div></div>
      <span class="pct">${pct(r.games / total)}</span></div></td></tr>`).join("")}</tbody></table>`;
}

function renderResults() {
  $("results").innerHTML = summary.results.length ? bars(summary.results) : `<p class="empty">No games yet.</p>`;
}

function groupTable(rows, label) {
  if (!rows.length) return `<p class="empty">No games yet.</p>`;
  return `<table><thead><tr><th>${label}</th><th class="num">Runs</th><th class="num">Games</th><th class="num">Win rate</th><th class="num">Avg turns</th></tr></thead>
    <tbody>${rows.map((g) => `<tr><td>${esc(g.key)}</td><td class="num">${g.runs}</td><td class="num">${g.games.toLocaleString()}</td>
      <td class="num">${pct(g.winRate)}</td><td class="num">${num(g.avgTurns)}</td></tr>`).join("")}</tbody></table>`;
}

function renderRuns(runs) {
  if (!runs.length) {
    $("runs").innerHTML = `<p class="empty">No runs yet.</p>`;
    return;
  }
  $("runs").innerHTML = `<table><thead><tr><th class="num">Run</th><th>Bot</th><th>Setup</th><th class="num">Games</th>
      <th class="num">Win rate</th><th class="num">Avg turns</th><th class="num">Avg fear</th><th class="num">Avg blight</th>
      <th class="num">ms/game</th><th>Uploaded</th></tr></thead><tbody>
    ${[...runs].reverse().map((r) => `<tr class="clickable" tabindex="0" data-run="${r.id}" data-testid="bot-run-row">
      <td class="num">${r.id}</td><td>${esc(r.bot)} <span class="hint">${esc(r.botVersion)}</span></td><td>${esc(setupLabel(r))}</td>
      <td class="num">${r.games.toLocaleString()}</td><td class="num">${pct(r.winRate)}</td><td class="num">${num(r.avgTurns)}</td>
      <td class="num">${num(r.avgFear)}</td><td class="num">${num(r.avgBlight)}</td><td class="num">${num(r.avgMs, 0)}</td>
      <td>${new Date(r.createdAt).toLocaleString([], { dateStyle: "medium", timeStyle: "short" })}</td></tr>`).join("")}
    </tbody></table>`;
  for (const row of $("runs").querySelectorAll("tr[data-run]")) {
    const open = () => showRun(row.dataset.run);
    row.addEventListener("click", open);
    row.addEventListener("keydown", (e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); open(); } });
  }
}

async function showRun(id) {
  const panel = $("run-detail");
  panel.hidden = false;
  $("detail-heading").textContent = `Run ${id}`;
  $("detail-body").innerHTML = `<p class="hint">Loading…</p>`;
  panel.scrollIntoView({ behavior: "smooth", block: "start" });
  try {
    const res = await fetch(`/api/bots/runs/${encodeURIComponent(id)}?games=50`, { cache: "no-store" });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const d = await res.json();
    const r = d.run;
    $("detail-heading").textContent = `Run ${r.id}: ${r.bot} ${r.botVersion}`;
    $("detail-body").innerHTML = `
      <p>${esc(setupLabel(r))}. ${r.games.toLocaleString()} games, win rate ${pct(r.winRate)}, ${num(r.avgTurns)} turns on average,
        ${num(r.avgMs, 0)} ms per game.${r.incompleteGames ? ` ${r.incompleteGames} more couldn't be finished by the runner.` : ""}</p>
      <h3>How games ended</h3>${bars(d.results)}
      <h3>Games ${d.games.length < r.games ? `(first ${d.games.length})` : ""}</h3>
      <p class="legend">Timeline per turn: <span class="f">fear generated</span>, <span class="b">blight on the island</span>.</p>
      <div class="scroll"><table><thead><tr><th class="num">Seed</th><th>Result</th><th class="num">Turns</th><th class="num">Fear</th>
        <th class="num">Blight</th><th class="num">Explorers / towns / cities</th><th class="num">Dahan</th><th>Timeline</th></tr></thead><tbody>
      ${d.games.map((g) => `<tr><td class="num">${g.seed}</td><td class="result-name ${g.win ? "win" : "loss"}">${esc(g.result)}</td>
        <td class="num">${g.turns}</td><td class="num">${g.fearGenerated ?? "–"}</td><td class="num">${g.blightOnIsland ?? "–"}${g.blightCardFlipped ? " ⚑" : ""}</td>
        <td class="num">${[g.explorers, g.towns, g.cities].map((v) => v ?? "–").join(" / ")}</td><td class="num">${g.dahan ?? "–"}</td>
        <td>${sparkline(g.timeline)}</td></tr>`).join("")}
      </tbody></table></div>`;
  } catch (err) {
    $("detail-body").innerHTML = `<p class="hint">Couldn't load run ${esc(id)}: ${esc(err.message)}</p>`;
  }
}

function sparkline(timeline) {
  if (!Array.isArray(timeline) || timeline.length < 2) return "";
  const W = 140, H = 28;
  const max = Math.max(1, ...timeline.map((t) => Math.max(t.fear ?? 0, t.blight ?? 0)));
  const path = (key) => timeline.map((t, i) => `${i ? "L" : "M"}${((i / (timeline.length - 1)) * W).toFixed(1)},${(H - ((t[key] ?? 0) / max) * H).toFixed(1)}`).join("");
  return `<svg class="timeline" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:28px;max-width:140px">
    <path class="fear" d="${path("fear")}"/><path class="blight" d="${path("blight")}"/></svg>`;
}

load();
