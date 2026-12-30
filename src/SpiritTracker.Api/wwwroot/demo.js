"use strict";

// Live dashboard for the load demo. Polls /api/demo/status (served by the load generator
// through the API) and draws everything with plain DOM and SVG: no libraries, no build.

const POLL_MS = 2000;
const HIDDEN_POLL_MS = 10000;
const HISTORY_MS = 6 * 60 * 1000;

const $ = (id) => document.getElementById(id);
const seenPods = new Set();
let firstRender = true;
let lastState = null;

const escapeHtml = (s) =>
  String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]);
const num = (n, digits = 0) => (n == null ? "–" : Number(n).toFixed(digits));

async function problemText(res) {
  try {
    const p = await res.json();
    return p.detail || p.title || `HTTP ${res.status}`;
  } catch {
    return `HTTP ${res.status}`;
  }
}

async function poll() {
  try {
    const res = await fetch("/api/demo/status", { cache: "no-store" });
    if (!res.ok) throw new Error(await problemText(res));
    render(await res.json());
    if ($("run-message").dataset.kind === "connection") setMessage("");
  } catch (err) {
    setMessage(`Can't reach the load demo: ${err.message}`, "error", "connection");
  } finally {
    setTimeout(poll, document.hidden ? HIDDEN_POLL_MS : POLL_MS);
  }
}

function setMessage(text, cls = "", kind = "") {
  const el = $("run-message");
  el.textContent = text;
  el.className = `hint ${cls}`;
  el.dataset.kind = kind;
}

// Starting a test can need a password (shared on a resume). Once it works, this browser
// remembers it, and the field stays hidden on later visits.
const PASSWORD_KEY = "spiritTracker.demoPassword";
let passwordRequired = false;

function showPasswordField(show) {
  $("password-field").hidden = !show;
}

fetch("/api/settings", { cache: "no-store" })
  .then((r) => (r.ok ? r.json() : {}))
  .then((settings) => {
    passwordRequired = !!settings.demoPasswordRequired;
    showPasswordField(passwordRequired && !localStorage.getItem(PASSWORD_KEY));
  })
  .catch(() => {});

$("start-form").addEventListener("submit", async (event) => {
  event.preventDefault();
  const button = $("start");
  const typed = $("demo-password").value.trim();
  const password = typed || localStorage.getItem(PASSWORD_KEY) || "";
  if (passwordRequired && !password) {
    showPasswordField(true);
    setMessage("Enter the demo password to start a test.", "error");
    $("demo-password").focus();
    return;
  }

  button.disabled = true;
  setMessage("Starting…");
  try {
    const headers = password ? { "X-Demo-Password": password } : {};
    const res = await fetch("/api/demo/runs", { method: "POST", headers });
    if (res.ok) {
      if (password) localStorage.setItem(PASSWORD_KEY, password);
      showPasswordField(false);
      render(await res.json());
      setMessage("Started. The first new replicas usually appear within a minute.");
    } else {
      if (res.status === 401) {
        localStorage.removeItem(PASSWORD_KEY);
        showPasswordField(true);
        $("demo-password").select();
      }
      button.disabled = false;
      setMessage(await problemText(res), "error");
    }
  } catch (err) {
    button.disabled = false;
    setMessage(`Couldn't start the test: ${err.message}`, "error");
  }
});

function render(s) {
  renderRun(s);
  renderTiles(s);
  renderCharts(s);
  renderPods(s);
  renderEvents(s);
  firstRender = false;
}

function renderRun(s) {
  const run = s.run;
  const state = $("run-state");
  const now = Date.parse(s.now);
  let text;
  if (run.state === "running") {
    const left = Math.max(0, Math.round(run.durationSeconds - run.elapsedSeconds));
    text = `Running: ${run.phase ?? "finishing"}, ${num(run.targetRps)} requests/s target, ${left}s left`;
  } else if (run.state === "cooldown") {
    const wait = Math.max(0, Math.ceil((Date.parse(run.nextStartAt) - now) / 1000));
    text = `Finished. Watch the autoscaler scale back down. Next test available in ${wait}s.`;
  } else if (run.endsAt) {
    text = "Idle. The last test has finished; start another whenever you like.";
  } else {
    text = "Idle. Start a test to watch the cluster react.";
  }
  state.className = `run-state ${run.state}`;
  state.innerHTML = `<span class="dot"></span>${escapeHtml(text)}`;
  $("start").disabled = run.state !== "idle";
  if (lastState === "running" && run.state !== "running" && $("run-message").dataset.kind !== "connection") setMessage("");
  lastState = run.state;

  const phases = $("phases");
  const total = run.durationSeconds || 1;
  phases.innerHTML = run.phases
    .map((p) => {
      const span = p.endsAt - p.startsAt;
      const done = run.state === "running" ? Math.min(Math.max((run.elapsedSeconds - p.startsAt) / span, 0), 1) : 0;
      const current = run.state === "running" && run.phase === p.name;
      return `<div class="phase${current ? " current" : ""}" style="flex:${span / total}" title="${escapeHtml(p.description)}">
          <div class="fill" style="width:${(done * 100).toFixed(1)}%"></div>
          <span class="name">${escapeHtml(p.name)} · ${Math.round(span)}s</span></div>`;
    })
    .join("");

  const c = s.cluster;
  $("platform").textContent = c.platform
    ? `Running on ${c.platform}${c.namespace ? `, namespace ${c.namespace}` : ""}.`
    : "";
  const note = $("cluster-note");
  note.hidden = c.available;
  note.textContent = c.available ? "" : c.message;
}

function renderTiles(s) {
  const { traffic, run, cluster } = s;
  const hpa = cluster.autoscaler;
  const live = cluster.pods.filter((p) => p.status !== "Terminating");
  const ready = live.filter((p) => p.ready).length;
  const last = s.history.at(-1);

  if (cluster.available) {
    const desired = hpa ? hpa.desiredReplicas : live.length;
    $("t-replicas").textContent = desired !== ready ? `${ready} → ${desired}` : String(ready);
    $("t-replicas-label").textContent = hpa ? `Ready replicas (${hpa.minReplicas}–${hpa.maxReplicas} allowed)` : "Ready replicas";
  } else {
    $("t-replicas").textContent = "–";
  }

  $("t-rps").textContent = num(traffic.rps, traffic.rps < 10 ? 1 : 0);
  $("t-rps-label").textContent = run.state === "running" ? `Requests/s served (target ${num(run.targetRps)})` : "Requests/s served";
  $("t-p95").textContent = traffic.p95Ms == null ? "–" : `${num(traffic.p95Ms)} ms`;
  const cpu = hpa?.currentCpuPercent ?? last?.cpuPercent;
  $("t-cpu").textContent = cpu == null ? "–" : `${cpu}%`;
  $("t-cpu-label").textContent = hpa?.targetCpuPercent ? `CPU, % of request (target ${hpa.targetCpuPercent}%)` : "CPU, % of request";
  $("t-failed").textContent = num(traffic.errorsPerSecond + traffic.shedPerSecond, 1);
}

// ---- charts ---------------------------------------------------------------------------

const W = 320, H = 150, PAD = { l: 30, r: 6, t: 8, b: 18 };

function niceMax(value, minimum) {
  const v = Math.max(value, minimum);
  const pow = 10 ** Math.floor(Math.log10(v));
  for (const step of [1, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10]) {
    if (step * pow >= v) return step * pow;
  }
  return v;
}

function drawChart(svg, { now, history, series, max, reference, integer = false, runs = [] }) {
  const x = (t) => PAD.l + ((t - (now - HISTORY_MS)) / HISTORY_MS) * (W - PAD.l - PAD.r);
  const y = (v) => H - PAD.b - (Math.min(v, max) / max) * (H - PAD.t - PAD.b);
  const parts = [];

  for (const [from, to] of runs) {
    const x1 = Math.max(x(from), PAD.l), x2 = Math.min(x(to), W - PAD.r);
    if (x2 > x1) parts.push(`<rect class="run-span" x="${x1}" y="${PAD.t}" width="${x2 - x1}" height="${H - PAD.t - PAD.b}"/>`);
  }
  for (const frac of [0, 0.5, 1]) {
    const v = max * frac;
    parts.push(`<line class="grid" x1="${PAD.l}" x2="${W - PAD.r}" y1="${y(v)}" y2="${y(v)}"/>`);
    parts.push(`<text class="axis" x="${PAD.l - 4}" y="${y(v) + 3}" text-anchor="end">${integer ? Math.round(v) : +v.toFixed(1)}</text>`);
  }
  for (const m of [6, 4, 2, 0]) {
    parts.push(`<text class="axis" x="${x(now - m * 60000)}" y="${H - 4}" text-anchor="${m === 0 ? "end" : "middle"}">${m === 0 ? "now" : `−${m}m`}</text>`);
  }
  if (reference != null) {
    parts.push(`<line class="s-dash" x1="${PAD.l}" x2="${W - PAD.r}" y1="${y(reference)}" y2="${y(reference)}"/>`);
  }

  const visible = history.filter((p) => p.t >= now - HISTORY_MS);
  for (const s of series) {
    // A null value breaks the line, so gaps (e.g. no latency while idle) aren't bridged.
    let d = "", area = "", open = false, lastX = 0;
    for (const p of visible) {
      const v = s.value(p);
      if (v == null) { if (open && s.area) area += `L${lastX},${y(0)}Z`; open = false; continue; }
      const px = x(p.t), py = y(v);
      if (!open) { d += `M${px},${py}`; if (s.area) area += `M${px},${y(0)}L${px},${py}`; open = true; }
      else if (s.step) { d += `H${px}V${py}`; if (s.area) area += `H${px}V${py}`; }
      else { d += `L${px},${py}`; if (s.area) area += `L${px},${py}`; }
      lastX = px;
    }
    if (open && s.area) area += `L${lastX},${y(0)}Z`;
    if (area) parts.push(`<path class="s-area" d="${area}"/>`);
    if (d) parts.push(`<path class="${s.cls}" d="${d}"/>`);
  }
  svg.innerHTML = parts.join("");
}

function runSpans(history) {
  const spans = [];
  let start = null;
  for (const p of history) {
    if (p.targetRps > 0 && start == null) start = p.t;
    if (p.targetRps <= 0 && start != null) { spans.push([start, p.t]); start = null; }
  }
  if (start != null) spans.push([start, history.at(-1).t]);
  return spans;
}

function renderCharts(s) {
  const now = Date.parse(s.now);
  const h = s.history;
  const runs = runSpans(h);
  const hpa = s.cluster.autoscaler;
  const maxOf = (f) => h.reduce((m, p) => Math.max(m, f(p) ?? 0), 0);

  drawChart($("chart-rps"), {
    now, history: h, runs,
    max: niceMax(maxOf((p) => Math.max(p.rps, p.targetRps)) * 1.1, s.run.peakRps * 1.1),
    series: [
      { value: (p) => p.rps, cls: "s-main", area: true },
      { value: (p) => (p.targetRps > 0 ? p.targetRps : null), cls: "s-dash" },
      { value: (p) => (p.failed > 0 ? p.failed : null), cls: "s-bad" },
    ],
  });

  drawChart($("chart-replicas"), {
    now, history: h, runs, integer: true,
    max: Math.max(hpa?.maxReplicas ?? 0, maxOf((p) => Math.max(p.ready, p.desired)), 2),
    series: [
      { value: (p) => (s.cluster.available ? p.ready : null), cls: "s-main", step: true, area: true },
      { value: (p) => (s.cluster.available ? p.desired : null), cls: "s-dash", step: true },
    ],
  });

  const target = hpa?.targetCpuPercent ?? null;
  drawChart($("chart-cpu"), {
    now, history: h, runs, integer: true, reference: target,
    max: niceMax(maxOf((p) => p.cpuPercent) * 1.1, (target ?? 70) * 1.5),
    series: [{ value: (p) => p.cpuPercent, cls: "s-main", area: true }],
  });

  drawChart($("chart-latency"), {
    now, history: h, runs, integer: true,
    max: niceMax(maxOf((p) => p.p95Ms) * 1.1, 50),
    series: [{ value: (p) => p.p95Ms, cls: "s-main" }],
  });
}

// ---- pods and events -------------------------------------------------------------------

function podClass(status) {
  if (status === "Ready") return "s-ready";
  if (status === "Terminating") return "s-leaving";
  if (["Starting", "ContainerCreating", "Pending", "PodInitializing"].includes(status)) return "s-starting";
  return "s-bad";
}

function age(fromIso, now) {
  if (!fromIso) return "";
  const sec = Math.max(0, Math.round((now - Date.parse(fromIso)) / 1000));
  if (sec < 90) return `${sec}s`;
  if (sec < 5400) return `${Math.round(sec / 60)}m`;
  if (sec < 172800) return `${Math.round(sec / 3600)}h`;
  return `${Math.round(sec / 86400)}d`;
}

function renderPods(s) {
  const now = Date.parse(s.now);
  const list = $("pods");
  if (!s.cluster.available) {
    list.innerHTML = `<li class="empty">No cluster to show here.</li>`;
    return;
  }
  const rpsByPod = new Map(s.traffic.byPod.map((p) => [p.pod, p.rps]));
  const target = s.cluster.autoscaler?.targetCpuPercent ?? 70;
  const scale = 250; // % of request at the right edge of the bar (the 250m limit)

  list.innerHTML = s.cluster.pods
    .map((p) => {
      const isNew = !firstRender && !seenPods.has(p.name);
      const pct = p.cpuMillicores != null && p.cpuRequestMillicores ? (p.cpuMillicores / p.cpuRequestMillicores) * 100 : null;
      const width = pct == null ? 0 : Math.min(pct / scale, 1) * 100;
      const suffix = p.name.split("-").at(-1);
      const rps = rpsByPod.get(p.name);
      const meta = [
        pct == null ? "CPU –" : `CPU ${num(p.cpuMillicores)}m (${Math.round(pct)}%)`,
        rps ? `${num(rps, 1)} req/s` : null,
        `age ${age(p.createdAt, now)}`,
      ].filter(Boolean).join(" · ");
      return `<li class="pod ${podClass(p.status)}${isNew ? " new" : ""}" data-testid="pod">
          <div class="pod-top"><span class="pod-name" title="${escapeHtml(p.name)}">${escapeHtml(suffix)}</span>
          <span class="chip">${escapeHtml(p.status)}</span></div>
          <div class="meter"><div class="fill${pct != null && pct > target ? " hot" : ""}" style="width:${width.toFixed(1)}%"></div>
          <div class="target" style="left:${((target / scale) * 100).toFixed(1)}%"></div></div>
          <div class="pod-meta">${escapeHtml(meta)}</div></li>`;
    })
    .join("");
  for (const p of s.cluster.pods) seenPods.add(p.name);
}

const KIND = { HorizontalPodAutoscaler: "autoscaler", Deployment: "deployment", ReplicaSet: "replica set", Pod: "pod" };

function renderEvents(s) {
  const list = $("events");
  if (!s.cluster.available) {
    list.innerHTML = `<li class="empty">No cluster to show here.</li>`;
    return;
  }
  if (s.cluster.events.length === 0) {
    list.innerHTML = `<li class="empty">Nothing recent. Start a test and the autoscaler's decisions appear here.</li>`;
    return;
  }
  list.innerHTML = s.cluster.events
    .map((e) => {
      const t = new Date(e.time).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23" });
      const count = e.count > 1 ? ` ×${e.count}` : "";
      return `<li class="${escapeHtml(e.type)}"><time datetime="${escapeHtml(e.time)}">${t}</time>
          <span class="what">${escapeHtml(e.reason)}${count} <span class="kind">${escapeHtml(KIND[e.kind] ?? e.kind)} ${escapeHtml(e.name)}</span></span>
          <span class="msg">${escapeHtml(e.message)}</span></li>`;
    })
    .join("");
}

poll();
