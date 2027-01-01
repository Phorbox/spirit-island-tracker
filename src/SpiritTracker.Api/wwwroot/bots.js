"use strict";

// The /bots page: bot runs from /api/bots/summary, drawn with plain DOM and SVG.

const $ = (id) => document.getElementById(id);
const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const pct = (r) => (r == null ? "–" : `${(r * 100).toFixed(r > 0 && r < 0.1 ? 1 : 0)}%`);
const num = (n, d = 1) => (n == null ? "–" : Number(n).toFixed(d));
const spiritName = (id) => id.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/\bS\b/g, "s");
const withAspect = (spirit, aspect) => spiritName(spirit) + (aspect ? ` (${spiritName(aspect)})` : "");
const setupLabel = (r) =>
  `${r.spirits.split(",").map(spiritName).join(" + ")}${r.aspect ? ` (${spiritName(r.aspect)})` : ""} · board ${r.boards}` +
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
  $("by-spirits").innerHTML = groupTable(summary.bySpirits.map((g) => { const [spirits, aspect] = g.key.split(":"); return { ...g, key: spirits.split(",").map(spiritName).join(" + ") + (aspect ? ` (${spiritName(aspect)})` : "") }; }), "Spirits");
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

// ---- Live now: runs in progress, pushed by the server (server-sent events) while the tab is
// visible. If the stream can't be used, the page polls every 2 seconds instead.

const LIVE_URL = "/api/bots/live?minutes=60";
const LIVE_STREAM_URL = "/api/bots/live/stream?minutes=60";
const LIVE_POLL_MS = 2000;
const STALE_AFTER_S = 20;
let liveTimer = null;
let liveStream = null;
let streamFailures = 0;

function liveUpdated(runs, how) {
  renderLive(runs);
  $("live-updated").textContent = `Updated ${new Date().toLocaleTimeString()} (${how})`;
}

function startLive() {
  stopLive();
  if (document.hidden) return;
  if (!("EventSource" in window) || streamFailures >= 3) { pollLive(); return; }
  liveStream = new EventSource(LIVE_STREAM_URL);
  liveStream.onmessage = (e) => {
    streamFailures = 0;
    liveUpdated(JSON.parse(e.data), "live");
  };
  liveStream.onerror = () => {
    // The browser reconnects by itself; after repeated failures, fall back to polling.
    if (++streamFailures >= 3) {
      $("live-updated").textContent = "The live stream isn't reachable; checking every 2 seconds instead.";
      stopLive();
      pollLive();
    }
  };
}

function stopLive() {
  clearTimeout(liveTimer);
  if (liveStream) { liveStream.close(); liveStream = null; }
}

const int = (n) => (n == null ? "–" : Math.round(n).toLocaleString());
const resultLabel = (r) => (r ?? "").replace(/^(Lose|Win)/, "").replace(/([a-z])([A-Z])/g, "$1 $2").toLowerCase();

function elapsed(fromIso) {
  const s = Math.max(0, (Date.now() - new Date(fromIso).getTime()) / 1000);
  if (s < 90) return `${Math.round(s)}s`;
  const m = Math.floor(s / 60);
  return m < 90 ? `${m}m` : `${Math.floor(m / 60)}h ${m % 60}m`;
}

async function pollLive() {
  clearTimeout(liveTimer);
  try {
    const res = await fetch(LIVE_URL, { cache: "no-store" });
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    liveUpdated(await res.json(), "checked");
  } catch (err) {
    $("live-updated").textContent = `Couldn't reach the live feed (${err.message}); retrying.`;
  }
  if (!document.hidden) liveTimer = setTimeout(pollLive, LIVE_POLL_MS);
}

// Nothing runs in a hidden tab; coming back reconnects (and retries the stream).
document.addEventListener("visibilitychange", () => {
  if (document.hidden) stopLive();
  else { streamFailures = 0; startLive(); }
});

function workerStatus(w) {
  if (w.status === "running" && w.secondsSinceUpdate > STALE_AFTER_S) return "stale";
  return w.status;
}

function renderLive(runs) {
  const running = runs.filter((w) => workerStatus(w) === "running");
  $("live-dot").classList.toggle("on", running.length > 0);
  if (!runs.length) {
    $("live-body").innerHTML = `<p class="empty">No bots are running right now. Runs from the last hour show here while they play.</p>`;
    return;
  }

  const sessions = new Map();
  for (const w of runs) {
    if (!sessions.has(w.sessionKey)) sessions.set(w.sessionKey, []);
    sessions.get(w.sessionKey).push(w);
  }
  $("live-body").innerHTML = [...sessions.values()].map(renderSession).join("");
}

function renderSession(workers) {
  const s = workers[0].state;
  if (s.kind === "matrix") return renderMatrixSession(workers);
  const live = workers.filter((w) => workerStatus(w) === "running");
  const sum = (k) => workers.reduce((t, w) => t + (w.state[k] ?? 0), 0);
  const winner = workers.find((w) => w.status === "won");
  const best = workers.map((w) => w.state.best).filter(Boolean)
    .sort((a, b) => b.turns - a.turns || (b.fear ?? 0) - (a.fear ?? 0))[0];
  const setup = `${(s.spirits ?? []).map(spiritName).join(" + ")} · board ${(s.boards ?? []).join(",")}` +
    (s.adversary ? ` · ${spiritName(s.adversary)} ${s.adversaryLevel ?? 0}` : "") + (s.seed != null ? ` · game seed ${s.seed}` : "");
  const status = winner
    ? `<span class="pill won">Won by ${esc(winner.label)}</span>`
    : live.length ? `<span class="pill running">${live.length} running</span>` : `<span class="pill">finished</span>`;

  return `<div class="session" data-testid="live-session">
    <div class="session-head">
      <h3>${esc(s.botTitle ?? s.bot ?? "Bot")} <span class="hint">${esc(s.botVersion ?? "")}</span></h3>
      ${status}
      <span class="hint">${esc(setup)}</span>
    </div>
    <div class="session-head">
      <span class="stat"><strong>${int(sum("attempts"))}</strong> attempts</span>
      <span class="stat"><strong>${int(sum("losses"))}</strong> losses</span>
      <span class="stat"><strong>${num(live.reduce((t, w) => t + (w.state.ratePerSec ?? 0), 0))}</strong> attempts/s</span>
      <span class="stat">best: <strong>${best ? `${best.turns} turns, fear ${best.fear ?? "–"}` : "–"}</strong></span>
      <span class="stat">running for <strong>${elapsed(workers.reduce((a, w) => (w.startedAt < a ? w.startedAt : a), workers[0].startedAt))}</strong></span>
    </div>
    <div class="workers">${workers.map(renderWorker).join("")}</div>
  </div>`;
}

function renderWorker(w) {
  const s = w.state, st = workerStatus(w);
  const last = s.last;
  const pill = { running: "running", won: "won", stale: "not reporting", stopped: "stopped", finished: "finished" }[st] ?? st;
  const doing = st === "won"
    ? `Won: ${esc(resultLabel(s.win?.result))} on turn ${s.win?.turns}, after ${int(s.losses)} losses.`
    : last
      ? `Last try: rewound to turn ${last.rewoundToTurn ?? "–"} (choice ${int(last.rewoundToChoice)}), ` +
        `then ${last.win ? "won" : `lost to ${esc(resultLabel(last.result))}`} on turn ${last.turns}, fear ${last.fear ?? "–"}.`
      : "Starting…";
  return `<article class="worker ${st === "won" ? "won" : ""}" data-testid="live-worker">
    <div class="worker-head"><strong>${esc(w.label)}</strong><span class="pill ${st}">${pill}</span></div>
    <dl>
      <dt>Attempts</dt><dd>${int(s.attempts)} <span class="hint">(${num(s.ratePerSec)}/s)</span></dd>
      <dt>Losses</dt><dd>${int(s.losses)}${s.incomplete ? ` <span class="hint">+${int(s.incomplete)} stalled</span>` : ""}</dd>
      <dt>Best</dt><dd>${s.best ? `${s.best.turns} turns · fear ${s.best.fear ?? "–"} · blight ${s.best.blight ?? "–"}` : "–"}</dd>
      <dt>Rewinding</dt><dd>${s.depth != null ? `last ${s.depth} turn${s.depth === 1 ? "" : "s"}` : "–"}</dd>
    </dl>
    <p class="doing">${doing}</p>
    ${strip(s.recent)}
  </article>`;
}

// ---- The spirit/aspect matrix: every spirit and aspect plays the same seeds, split across shards.

function renderMatrixSession(workers) {
  const s = workers[0].state;
  const live = workers.filter((w) => workerStatus(w) === "running");
  const sum = (k) => workers.reduce((t, w) => t + (w.state[k] ?? 0), 0);
  const total = s.totalCombos ?? sum("combos");
  const done = sum("combosDone");
  const status = live.length ? `<span class="pill running">${live.length} running</span>` : `<span class="pill">finished</span>`;
  const share = total ? Math.round((done / total) * 100) : 0;
  return `<div class="session" data-testid="live-session">
    <div class="session-head">
      <h3>${esc(s.botTitle ?? "Spirit matrix")} <span class="hint">${esc(s.bot ?? "")} ${esc(s.botVersion ?? "")}</span></h3>
      ${status}
      <span class="hint">every spirit and aspect · ${s.gamesPerCombo ?? "–"} games each · board ${esc((s.boards ?? []).join(","))} · seeds from ${s.seed ?? "–"}</span>
    </div>
    <div class="session-head">
      <span class="stat"><strong>${int(done)}</strong> of ${int(total)} combinations</span>
      <span class="stat"><strong>${int(sum("games"))}</strong> games</span>
      <span class="stat"><strong>${int(sum("wins"))}</strong> wins</span>
      <span class="stat"><strong>${int(sum("unfinished"))}</strong> unfinished</span>
      <span class="stat">running for <strong>${elapsed(workers.reduce((a, w) => (w.startedAt < a ? w.startedAt : a), workers[0].startedAt))}</strong></span>
    </div>
    <div class="rate matrix-progress"><div class="track"><div class="fill" style="width:${share}%"></div></div><span class="pct">${share}%</span></div>
    <div class="workers">${workers.map(renderMatrixWorker).join("")}</div>
  </div>`;
}

function renderMatrixWorker(w) {
  const s = w.state, st = workerStatus(w);
  const pill = { running: "running", stale: "not reporting", stopped: "stopped", finished: "finished" }[st] ?? st;
  const now = s.current && st === "running"
    ? `Playing ${esc(withAspect(s.current.spirit, s.current.aspect))}, game ${s.current.game} of ${s.current.games}.`
    : st === "finished" ? "Done." : "–";
  const recent = Array.isArray(s.recent) ? [...s.recent].reverse() : [];
  return `<article class="worker" data-testid="live-worker">
    <div class="worker-head"><strong>${esc(w.label)}</strong><span class="pill ${st}">${pill}</span></div>
    <dl>
      <dt>Combinations</dt><dd>${int(s.combosDone)} of ${int(s.combos)}</dd>
      <dt>Games</dt><dd>${int(s.games)} <span class="hint">(${int(s.wins)} won, ${int(s.unfinished)} unfinished)</span></dd>
    </dl>
    <p class="doing">${now}</p>
    ${recent.length ? `<table class="matrix-recent"><thead><tr><th>Just finished</th><th class="num">Wins</th><th class="num">Turns</th><th class="num">Fear</th></tr></thead><tbody>
      ${recent.map((c) => `<tr><td>${esc(withAspect(c.spirit, c.aspect))}${c.unfinished ? ` <span class="hint" title="${esc(c.problem ?? "")}">+${c.unfinished} unfinished</span>` : ""}</td>
        <td class="num">${c.wins}/${c.games}</td><td class="num">${num(c.turns)}</td><td class="num">${num(c.fear)}</td></tr>`).join("")}
    </tbody></table>` : ""}
  </article>`;
}

// The last attempts, oldest on the left: bar height = turns survived, opacity = fear generated.
function strip(recent) {
  if (!Array.isArray(recent) || !recent.length) return "";
  const W = 240, H = 34, n = recent.length, bw = W / Math.max(n, 30);
  const maxT = Math.max(6, ...recent.map((r) => r.t ?? 0));
  const maxF = Math.max(1, ...recent.map((r) => r.f ?? 0));
  const bars = recent.map((r, i) => {
    const h = Math.max(1, ((r.t ?? 0) / maxT) * (H - 2));
    const o = (0.3 + 0.7 * ((r.f ?? 0) / maxF)).toFixed(2);
    return `<rect x="${(i * bw).toFixed(1)}" y="${(H - h).toFixed(1)}" width="${Math.max(1, bw - 1).toFixed(1)}" height="${h.toFixed(1)}" opacity="${o}"${r.w ? ' style="fill:var(--good)"' : ""}><title>${r.t} turns, fear ${r.f}</title></rect>`;
  }).join("");
  return `<svg class="strip" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" role="img" aria-label="Turns survived in the last ${n} attempts">
    <line class="baseline" x1="0" x2="${W}" y1="${H - 0.5}" y2="${H - 0.5}"/>${bars}</svg>`;
}

load();
startLive();
