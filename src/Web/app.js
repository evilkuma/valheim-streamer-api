"use strict";
// Веб-интерфейс Valheim Streamer API. Без зависимостей: работает в локальной сети без интернета.

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];
const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const fmtTime = ts => new Date(ts).toLocaleTimeString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const fmtDate = ts => new Date(ts).toLocaleString("ru-RU", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit", second: "2-digit" });

const IMPACT = { good: "хорошее", bad: "плохое", chaos: "хаос", neutral: "служебное" };
const SIDE = { client: "у игрока", server: "на сервере" };
const CATEGORY = {
  buff: "Баффы и проклятия", command: "Команды", debug: "Отладка", environment: "Погода и время",
  inventory: "Инвентарь", location: "Телепорты", spawn: "Спавн", system: "Система", trap: "Ловушки",
};
const ERRORS = [
  ["bad_request", 400, "Неверные параметры или тело запроса"],
  ["unauthorized", 401, "Нет ключа или ключ неверный"],
  ["forbidden", 403, "Запрещено настройками (например, события на других игроках)"],
  ["unknown_action", 404, "Такого события нет"],
  ["player_not_found", 404, "Игрок с таким именем не найден на сервере"],
  ["player_required", 400, "На выделенном сервере нужно указать playerName"],
  ["limit_exceeded", 400, "Параметр вне допустимых пределов"],
  ["player_dead", 409, "Персонаж мёртв"],
  ["busy", 409, "Действие уже выполняется (например, телепорт)"],
  ["no_space", 409, "Рядом нет места (праздник викингов)"],
  ["version_mismatch", 409, "Разные версии мода на клиенте и сервере"],
  ["cooldown", 429, "Событие на перезарядке; в details.retryAfter — сколько секунд ждать"],
  ["rate_limited", 429, "Слишком много запросов в секунду"],
  ["failed", 422, "Событие не получилось (причина в message)"],
  ["not_in_game", 503, "Игра в меню или персонаж ещё не загружен"],
  ["server_mod_missing", 503, "На сервере нет мода — серверные события недоступны"],
  ["target_mod_missing", 503, "У целевого игрока нет мода"],
  ["unavailable", 503, "Функция отключена (например, после обновления игры)"],
  ["timeout", 504, "Событие не ответило вовремя"],
  ["internal", 500, "Ошибка мода — подробности в разделе «Лог»"],
];

// ───────────────────────────────────────── ключ и запросы

const params = new URLSearchParams(location.search);
if (params.get("key")) {
  localStorage.setItem("vsa.key", params.get("key"));
  history.replaceState(null, "", location.pathname + location.hash);
}
let apiKey = localStorage.getItem("vsa.key") || "";
$("#keyInput").value = apiKey;
$("#keyForm").addEventListener("submit", e => {
  e.preventDefault();
  apiKey = $("#keyInput").value.trim();
  localStorage.setItem("vsa.key", apiKey);
  toast("Ключ сохранён в этом браузере");
  boot();
});

async function api(path, body, method) {
  const res = await fetch("/api/" + path, {
    method: method || (body === undefined ? "GET" : "POST"),
    headers: { "X-Api-Key": apiKey, "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  let json;
  try { json = await res.json(); } catch { json = { ok: false, error: { code: "http_" + res.status, message: res.statusText } }; }
  json.httpStatus = res.status;
  return json;
}

function toast(text) {
  const t = document.createElement("div");
  t.className = "toast";
  t.setAttribute("role", "status");
  t.textContent = text;
  document.body.append(t);
  setTimeout(() => t.remove(), 3200);
}

// ───────────────────────────────────────── навигация

function show(page) {
  $$("#nav button").forEach(b => b.dataset.page === page ? b.setAttribute("aria-current", "page") : b.removeAttribute("aria-current"));
  $$("main > section").forEach(s => s.hidden = s.id !== "page-" + page);
  location.hash = page;
  if (page === "stats") loadStats();
  if (page === "connect") renderConnect();
  if (page === "roulette" && status) loadRoulettes();
  if (page === "overlay" && status) loadOverlay();
}
$("#nav").addEventListener("click", e => { if (e.target.dataset.page) show(e.target.dataset.page); });

// ───────────────────────────────────────── статус

let status = null;

async function loadStatus() {
  const r = await api("_meta/status");
  if (!r.ok) {
    status = null;
    setState("#nodeState", "bad", r.httpStatus === 401 ? "Нужен ключ API" : "Нет связи с модом",
      r.httpStatus === 401 ? "Введите Security.ApiKey из конфига справа" : (r.error?.message || ""));
    $("#gameState").innerHTML = ""; $("#serverState").innerHTML = "";
    return false;
  }
  status = r.data;
  renderStatus();
  return true;
}

function setState(sel, level, title, sub) {
  $(sel).innerHTML = `<span class="dot ${level}"></span><strong>${esc(title)}</strong>${sub ? `<small>${esc(sub)}</small>` : ""}`;
}

const ROLE = { menu: "в меню", client: "клиент", host: "хост", dedicated: "выделенный сервер" };

function renderStatus() {
  const s = status, g = s.game;
  setState("#nodeState", "ok", `Мод ${s.node.version}`, ROLE[s.node.role] || s.node.role);
  if (!g.inGame) setState("#gameState", "warn", "Не в мире", "события ответят not_in_game");
  else if (g.player) setState("#gameState", g.player.dead ? "bad" : "ok", g.player.name, g.player.dead ? "мёртв" : `мир ${g.world}`);
  else setState("#gameState", "ok", g.world, "сервер");

  if (g.server) {
    const st = { present: ["ok", "Мод на сервере"], missing: ["bad", "На сервере нет мода"], incompatible: ["bad", "Другая версия мода на сервере"], unknown: ["warn", "Проверка сервера…"] }[g.server.mod] || ["warn", g.server.mod];
    setState("#serverState", st[0], st[1], g.server.version ? `версия ${g.server.version}` : "");
  } else if (g.peers) {
    const withMod = g.peers.filter(p => p.mod === "ok").length;
    setState("#serverState", "ok", `Игроков: ${g.peers.length}`, `с модом: ${withMod}`);
  } else $("#serverState").innerHTML = "";

  const warn = [];
  const missing = Object.entries(s.unavailablePrefabs || {});
  if (missing.length) warn.push(`Отключены после обновления игры: ${missing.map(([n, r]) => `${n} (${r})`).join(", ")}.`);
  if (g.server && g.server.mod === "missing") warn.push("На сервере нет мода: серверные события (время, телепорт в биом) и события на других игроках недоступны.");
  if (s.config.developerMode) warn.push("Включён режим разработчика: доступен спавн любого префаба. На стриме лучше выключить.");
  $("#warnings").innerHTML = warn.map(w => `<div class="warnbox">${esc(w)}</div>`).join("");

  const pos = g.player ? `${g.player.position.x}, ${g.player.position.z} (высота ${g.player.position.y})` : "—";
  $("#facts").innerHTML = `
    <div class="facts"><h3>Этот узел</h3><dl>
      <dt>Роль</dt><dd>${esc(ROLE[s.node.role] || s.node.role)}</dd>
      <dt>HTTP</dt><dd>${esc(s.node.http.bind)}:${s.node.http.port}</dd>
      <dt>Работает</dt><dd>${Math.floor(s.node.uptimeSeconds / 60)} мин</dd>
    </dl></div>
    <div class="facts"><h3>Игра</h3><dl>
      <dt>Мир</dt><dd>${esc(g.world || "—")}</dd>
      <dt>Персонаж</dt><dd>${g.player ? `${esc(g.player.name)}, здоровье ${g.player.health} из ${g.player.maxHealth}` : "—"}</dd>
      <dt>Позиция</dt><dd>${esc(pos)}</dd>
      ${g.peers ? `<dt>Игроки</dt><dd>${g.peers.map(p => `${esc(p.name)} <span class="muted small">${p.mod === "ok" ? "мод есть" : p.mod === "missing" ? "без мода" : "другая версия"}</span>`).join("<br>") || "никого"}</dd>` : ""}
    </dl></div>
    <div class="facts"><h3>Настройки</h3><dl>
      <dt>Чужие игроки</dt><dd>${(g.server ? g.server.allowCrossPlayer : s.config.allowCrossPlayer) ? "можно вызывать события на других" : "только на себе"}</dd>
      <dt>Время суток</dt><dd>${(g.server ? g.server.allowTimeChange : s.config.allowTimeChange) ? "события могут перематывать" : "менять запрещено"}</dd>
      <dt>Лимит</dt><dd>${s.config.maxRequestsPerSecond || "без ограничения"} запросов в секунду</dd>
      <dt>Спавн</dt><dd>до ${s.config.maxSpawnCreatures} существ, до ${s.config.maxSpawnItems} стаков</dd>
    </dl></div>`;
}

// ───────────────────────────────────────── журнал и сага

let journal = [];
let lastSeq = 0;
let stream = null;

function describe(e) {
  if (e.kind === "death") return { title: "Смерть персонажа", cls: "death" };
  return { title: e.title || e.action, cls: (e.ok ? "" : "failed ") + "impact-" + (e.impact || "neutral") };
}

function addEntries(entries, fresh) {
  for (const e of entries) {
    if (e.seq <= lastSeq) continue;
    lastSeq = e.seq;
    journal.push(e);
    if (journal.length > 500) journal.shift();
    sagaItem(e, fresh);
  }
  $("#sagaEmpty").hidden = journal.length > 0;
  renderJournal();
  if (fresh && !$("#page-stats").hidden) loadStatsSoon();
}

function sagaItem(e, fresh) {
  const d = describe(e);
  const li = document.createElement("li");
  li.className = d.cls + (fresh ? " fresh" : "");
  const who = [e.target && `игрок ${e.target}`, e.source?.user && `от ${e.source.user}`, e.source?.amount != null && `${e.source.amount} ${e.source.currency || ""}`].filter(Boolean).join(", ");
  li.innerHTML = `<div class="when">${fmtTime(e.ts)}${e.roulette ? ` — рулетка «${esc(e.roulette)}»` : ""}</div>
    <div class="what">${esc(d.title)}</div>
    ${who ? `<div class="who">${esc(who)}</div>` : ""}
    ${!e.ok && e.kind !== "death" ? `<div class="err">${esc(e.error)}: ${esc(e.message)}</div>` : ""}`;
  const saga = $("#saga");
  saga.prepend(li);
  while (saga.children.length > 30) saga.lastChild.remove();
}

function renderJournal() {
  const q = $("#journalSearch").value.trim().toLowerCase();
  const f = $("#journalFilter").value;
  const rows = journal.filter(e => {
    if (f === "ok" && !(e.kind === "action" && e.ok)) return false;
    if (f === "fail" && !(e.kind === "action" && !e.ok)) return false;
    if (f === "death" && e.kind !== "death") return false;
    if (!q) return true;
    return [e.action, e.title, e.target, e.source?.user].some(v => v && v.toLowerCase().includes(q));
  }).slice(-300).reverse();
  $("#journalRows").innerHTML = rows.map(e => {
    const d = describe(e);
    const src = e.source ? [e.source.user, e.source.amount != null ? `${e.source.amount} ${e.source.currency || ""}` : null, e.source.platform].filter(Boolean).join(", ") : "";
    const res = e.kind === "death" ? "—" : e.ok ? "выполнено" : `<span style="color:var(--blood)">${esc(e.error)}</span> <span class="muted small">${esc(e.message)}</span>`;
    return `<tr class="${d.cls}"><td class="small muted">${fmtDate(e.ts)}</td>
      <td><span class="tag">${esc(d.title)}</span>${e.action ? ` <span class="muted small">${esc(e.action)}</span>` : ""}${e.origin === "remote" ? ' <span class="muted small">через сервер</span>' : ""}${e.roulette ? ` <span class="muted small">рулетка ${esc(e.roulette)}</span>` : ""}</td>
      <td>${esc(e.target || "")}</td><td>${esc(src)}</td><td>${res}</td><td class="num">${e.durationMs ?? ""}</td></tr>`;
  }).join("");
  $("#journalEmpty").hidden = rows.length > 0;
}
$("#journalSearch").addEventListener("input", renderJournal);
$("#journalFilter").addEventListener("change", renderJournal);

function openStream() {
  if (stream) stream.close();
  stream = new EventSource(`/api/_meta/stream?log=1&since=${lastSeq}&key=${encodeURIComponent(apiKey)}`);
  stream.addEventListener("action", m => addEntries([JSON.parse(m.data)], true));
  stream.addEventListener("log", m => addLog([JSON.parse(m.data)]));
}

// ───────────────────────────────────────── каталог событий

let actions = [];
const impactFilter = new Set();

async function loadActions() {
  const r = await api("_meta/actions?all=1");
  if (!r.ok) return;
  actions = r.data.actions;
  renderActions();
}

function renderActions() {
  const q = $("#actionSearch").value.trim().toLowerCase();
  const showHidden = $("#showHidden").checked;
  const list = actions.filter(a =>
    (showHidden || !a.hidden) &&
    (impactFilter.size === 0 || impactFilter.has(a.impact)) &&
    (!q || a.id.includes(q) || (a.title || "").toLowerCase().includes(q)));

  const open = new Set($$("#actionList details[open]").map(d => d.dataset.id));
  const byCat = {};
  list.forEach(a => (byCat[a.category] ||= []).push(a));
  $("#actionList").innerHTML = Object.keys(byCat).sort((x, y) => (CATEGORY[x] || x).localeCompare(CATEGORY[y] || y, "ru")).map(cat => `
    <div class="category"><h2>${esc(CATEGORY[cat] || cat)}</h2>
    ${byCat[cat].map(a => `
      <details class="action impact-${a.impact}" data-id="${esc(a.id)}" ${open.has(a.id) ? "open" : ""}>
        <summary><span class="title">${esc(a.title)}</span><span class="id">${esc(a.id)}</span>
          <span class="tag">${IMPACT[a.impact]}</span>${a.roulette ? '<span class="muted small">для рулетки</span>' : ""}
          ${a.cooldownSeconds ? `<span class="cd">перезарядка ${a.cooldownSeconds} с</span>` : ""}</summary>
        <div class="body">
          <p>${esc(a.description)}</p>
          <p class="muted small">Выполняется ${SIDE[a.side]}, ответ ждём до ${a.timeoutSeconds} с.</p>
          ${a.params.length ? `<div class="params">${a.params.map(p => paramInput(a, p)).join("")}</div>` : ""}
          <div class="row">
            <button class="btn primary" data-run="${esc(a.id)}">Запустить</button>
            <label class="small muted" for="cd-${esc(a.id)}">Перезарядка, с</label>
            <input id="cd-${esc(a.id)}" type="number" min="0" max="86400" step="1" style="width:90px" value="${a.cooldownSeconds}">
            <button class="btn" data-cd="${esc(a.id)}">Сохранить</button>
            ${a.cooldownSeconds !== a.defaultCooldownSeconds ? `<button class="btn" data-cdreset="${esc(a.id)}">По умолчанию (${a.defaultCooldownSeconds} с)</button>` : ""}
          </div>
          <pre class="result" hidden></pre>
        </div>
      </details>`).join("")}
    </div>`).join("") || `<p class="empty">Ничего не найдено. Сбросьте фильтры.</p>`;
}

function paramInput(a, p) {
  const id = `p-${a.id}-${p.name}`;
  const range = p.min != null || p.max != null ? ` от ${p.min ?? "…"} до ${p.max ?? "…"}` : "";
  let input;
  if (p.allowed) input = `<select id="${esc(id)}" data-param="${esc(p.name)}">${p.required ? "" : '<option value="">—</option>'}${p.allowed.map(v => `<option ${v === p.default ? "selected" : ""}>${esc(v)}</option>`).join("")}</select>`;
  else if (p.type === "boolean") input = `<input id="${esc(id)}" type="checkbox" data-param="${esc(p.name)}" ${p.default ? "checked" : ""}>`;
  else input = `<input id="${esc(id)}" data-param="${esc(p.name)}" ${p.type === "integer" || p.type === "number" ? `type="number" step="${p.type === "integer" ? 1 : "any"}"` : ""} placeholder="${esc(p.default ?? "")}" ${p.min != null ? `min="${p.min}"` : ""} ${p.max != null ? `max="${p.max}"` : ""}>`;
  return `<label for="${esc(id)}">${esc(p.name)}${p.required ? " *" : ""}</label>${input}<span class="hint">${esc(p.description)}${range}</span>`;
}

function collectArgs(details) {
  const body = {};
  $$("[data-param]", details).forEach(el => {
    const name = el.dataset.param;
    const p = actions.find(a => a.id === details.dataset.id).params.find(x => x.name === name);
    if (el.type === "checkbox") { if (el.checked !== !!p.default) body[name] = el.checked; return; }
    if (el.value === "") return;
    body[name] = p.type === "integer" || p.type === "number" ? Number(el.value) : el.value;
  });
  const player = $("#runPlayer").value.trim();
  const user = $("#runUser").value.trim();
  if (player) body.playerName = player;
  body.source = { user: user || "веб-интерфейс", platform: "web" };
  return body;
}

$("#actionList").addEventListener("click", async e => {
  const run = e.target.dataset.run, cd = e.target.dataset.cd, reset = e.target.dataset.cdreset;
  if (!run && !cd && !reset) return;
  const details = e.target.closest("details");
  const out = $(".result", details);
  if (run) {
    e.target.disabled = true;
    out.hidden = false; out.className = "result"; out.textContent = "Выполняется…";
    try {
      const r = await api(run, collectArgs(details));
      delete r.httpStatus;
      out.className = "result " + (r.ok ? "ok" : "fail");
      out.textContent = JSON.stringify(r, null, 2);
    } finally { e.target.disabled = false; }
    return;
  }
  const id = cd || reset;
  const seconds = reset ? null : Number($(`#cd-${CSS.escape(id)}`).value);
  const r = await api("_meta/cooldowns", { action: id, seconds });
  if (r.ok) { toast(reset ? "Перезарядка сброшена" : `Перезарядка: ${r.data.cooldownSeconds} с`); loadActions(); }
  else toast(r.error.message);
});
$("#actionSearch").addEventListener("input", renderActions);
$("#showHidden").addEventListener("change", renderActions);
$("#actionFilters").addEventListener("click", e => {
  const imp = e.target.dataset.impact;
  if (!imp) return;
  impactFilter.has(imp) ? impactFilter.delete(imp) : impactFilter.add(imp);
  e.target.setAttribute("aria-pressed", impactFilter.has(imp));
  renderActions();
});

// ───────────────────────────────────────── статистика

let statsTimer = null;
function loadStatsSoon() { clearTimeout(statsTimer); statsTimer = setTimeout(loadStats, 800); }

async function loadStats() {
  const r = await api("_meta/stats?period=" + $("#statsPeriod").value);
  if (!r.ok) { $("#statsBody").innerHTML = `<p class="empty">${esc(r.error?.message)}</p>`; return; }
  const s = r.data;
  if (!s.total && !s.deaths) {
    $("#statsBody").innerHTML = `<p class="empty">За этот период событий нет${s.historyLoaded ? "" : " (история ещё загружается)"}.</p>`;
    return;
  }
  const max = Math.max(...s.actions.map(a => a.count), 1);
  const errRate = s.total ? Math.round(100 * s.failed / s.total) : 0;
  $("#statsBody").innerHTML = `
    <div class="totals">
      <div><b>${s.total}</b><span>событий</span></div>
      <div><b>${s.ok}</b><span>выполнено</span></div>
      <div><b>${errRate}%</b><span>с ошибкой</span></div>
      <div><b>${s.deaths}</b><span>смертей, ${s.lethalDeaths} после событий</span></div>
    </div>
    <h2>События</h2>
    <table><thead><tr><th>Событие</th><th style="width:28%"></th><th class="num">раз</th><th class="num">ошибок</th><th class="num">летальность</th><th class="num">среднее, мс</th></tr></thead>
    <tbody>${s.actions.map(a => `<tr class="impact-${a.impact || "neutral"}">
      <td>${esc(a.title)} <span class="muted small">${esc(a.action)}</span></td>
      <td><div class="bar" style="width:${Math.round(100 * a.count / max)}%"></div></td>
      <td class="num">${a.count}</td><td class="num">${a.failed || ""}</td>
      <td class="num">${a.lethal ? `${Math.round(a.lethality * 100)}% (${a.lethal})` : ""}</td>
      <td class="num">${a.avgMs}</td></tr>`).join("")}</tbody></table>
    ${s.viewers.length ? `<h2>Зрители</h2><table><thead><tr><th>Зритель</th><th class="num">событий</th><th>Сумма</th><th>Последнее</th></tr></thead>
      <tbody>${s.viewers.map(v => `<tr><td>${esc(v.user)}</td><td class="num">${v.count}</td>
      <td>${Object.entries(v.amounts).map(([c, n]) => `${Math.round(n * 100) / 100} ${esc(c === "?" ? "" : c)}`).join(", ")}</td>
      <td class="small muted">${fmtDate(v.lastTs)}</td></tr>`).join("")}</tbody></table>` : ""}
    ${Object.keys(s.errors).length ? `<h2>Ошибки</h2><table><thead><tr><th>Код</th><th class="num">раз</th><th>Что значит</th></tr></thead>
      <tbody>${Object.entries(s.errors).map(([c, n]) => `<tr><td><code>${esc(c)}</code></td><td class="num">${n}</td><td class="muted">${esc((ERRORS.find(x => x[0] === c) || [])[2] || "")}</td></tr>`).join("")}</tbody></table>` : ""}`;
}
$("#statsPeriod").addEventListener("change", loadStats);
$("#statsRefresh").addEventListener("click", loadStats);

// ───────────────────────────────────────── лог

let logLines = [];
let logSeq = 0;

function addLog(lines) {
  for (const l of lines) {
    if (l.seq <= logSeq) continue;
    logSeq = l.seq;
    logLines.push(l);
    if (logLines.length > 500) logLines.shift();
  }
  renderLog();
}

function renderLog() {
  const lvl = $("#logLevel").value;
  const box = $("#logBox");
  box.innerHTML = logLines.filter(l => !lvl || l.level === "error" || (lvl === "warning" && l.level === "warning"))
    .map(l => `<div class="${l.level}"><span class="t">${fmtTime(l.ts)}</span> ${esc(l.message)}</div>`).join("");
  if ($("#logFollow").checked) box.scrollTop = box.scrollHeight;
}
$("#logLevel").addEventListener("change", renderLog);

// ───────────────────────────────────────── подключение

let exampleTab = "curl";
let exampleAction = "spawn/golden-rain";

function baseUrls() {
  const port = status?.node.http.port || location.port || 8080;
  const addrs = status?.node.http.addresses || [];
  const local = status && (status.node.http.bind === "127.0.0.1" || status.node.http.bind === "localhost");
  return { here: `${location.protocol}//${location.host}`, lan: local ? [] : addrs.map(a => `http://${a}:${port}`), local, port };
}

function exampleBody(a) {
  const body = {};
  (a?.params || []).filter(p => p.required).forEach(p => body[p.name] = p.allowed ? p.allowed[0] : p.type === "string" ? "текст" : 1);
  body.source = { user: "%user%", platform: "twitch" };
  return body;
}

function examples(a, url) {
  const body = JSON.stringify(exampleBody(a));
  const id = a?.id || exampleAction;
  return {
    curl: `curl -X POST "${url}/api/${id}" \\\n  -H "X-Api-Key: ${apiKey || "ВАШ_КЛЮЧ"}" \\\n  -H "Content-Type: application/json" \\\n  -d '${body.replace(/%user%/g, "Odin")}'`,
    powershell: `Invoke-RestMethod -Method Post -Uri "${url}/api/${id}" \`\n  -Headers @{ "X-Api-Key" = "${apiKey || "ВАШ_КЛЮЧ"}" } \`\n  -ContentType "application/json; charset=utf-8" \`\n  -Body '${body.replace(/%user%/g, "Odin")}'`,
    streamerbot: streamerBotCode(url),
  };
}

function streamerBotCode(url) {
  return `using System;
using System.Globalization;
using System.Net.Http;
using System.Text;
using Newtonsoft.Json.Linq;

// Valheim Streamer API: вызывает событие из аргумента valheimAction.
// Ключ хранится в глобальной переменной valheimApiKey.
// Понимает аргументы Twitch (user, bits), DonationAlerts (daUsername, daAmount, daCurrency, daMessage)
// и Donatty (donatty.donation.username / amount / currency / message).
public class CPHInline
{
    private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };

    public bool Execute()
    {
        string action = Arg("valheimAction") ?? "spawn/golden-rain";

        JObject body;
        try { body = JObject.Parse(Arg("valheimBody") ?? "{}"); }
        catch { CPH.LogError("Valheim: valheimBody — не JSON"); return false; }

        // Кто вызвал событие: попадёт в журнал, статистику и оверлей
        var source = new JObject();
        string platform = Has("daAmount") ? "donationalerts" : Has("donatty.donation.amount") ? "donatty" : "twitch";
        Put(source, "user", Arg("daUsername") ?? Arg("donatty.donation.username") ?? Arg("user"));
        Put(source, "platform", platform);
        Put(source, "message", Arg("daMessage") ?? Arg("donatty.donation.message") ?? Arg("tipMessage") ?? Arg("message"));
        string currency = Arg("daCurrency") ?? Arg("donatty.donation.currency") ?? Arg("tipCurrency") ?? (Has("bits") ? "bits" : null);
        Put(source, "currency", currency);
        string amount = Arg("daAmount") ?? Arg("donatty.donation.amount") ?? Arg("tipAmount") ?? Arg("bits");
        double value;
        if (amount != null && double.TryParse(amount.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            source["amount"] = value;
        body["source"] = source;

        var request = new HttpRequestMessage(HttpMethod.Post, "${url}/api/" + action);
        request.Headers.Add("X-Api-Key", CPH.GetGlobalVar<string>("valheimApiKey", true));
        request.Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json");

        try
        {
            var response = Http.SendAsync(request).GetAwaiter().GetResult();
            string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            CPH.SetArgument("valheimResult", text);
            CPH.SetArgument("valheimOk", response.IsSuccessStatusCode);
            CPH.LogInfo("Valheim " + action + ": " + text);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            CPH.LogError("Valheim " + action + ": " + ex.Message);
            CPH.SetArgument("valheimOk", false);
            return false;
        }
    }

    private bool Has(string name) { return args.ContainsKey(name) && args[name] != null; }
    private string Arg(string name)
    {
        if (!Has(name)) return null;
        string v = args[name].ToString().Trim();
        return v.Length == 0 ? null : v;
    }
    private static void Put(JObject o, string key, string value) { if (value != null) o[key] = value; }
}`;
}

function renderConnect() {
  const u = baseUrls();
  const lanUrl = u.lan[0] || u.here;
  const visible = actions.filter(a => !a.hidden);
  const a = actions.find(x => x.id === exampleAction) || visible[0];
  const ex = examples(a, lanUrl);
  const overlayUrl = status?.keys?.overlay ? `${lanUrl}/overlay?key=${status.keys.overlay}` : null;

  $("#connectBody").innerHTML = `
    <h2>Адрес</h2>
    ${u.local ? `<div class="warnbox">HTTP слушает только этот ПК (BindAddress = 127.0.0.1). Чтобы подключаться со второго ПК, поставьте в конфиге BindAddress = 0.0.0.0 и перезапустите игру.</div>` : ""}
    <p>${u.lan.length ? `Со второго ПК в локальной сети: ${u.lan.map(x => `<code>${esc(x)}</code>`).join(" или ")}.` : ""} С этого ПК: <code>http://127.0.0.1:${u.port}</code>.
    Если со второго ПК не открывается, разрешите порт ${u.port} в брандмауэре Windows (входящие TCP).</p>

    <h2>Ключи</h2>
    <p>Ключ API даёт полный доступ — храните его как пароль. Он лежит в <code>BepInEx/config/ru.evilkuma.valheimstreamerapi.cfg</code>, параметр <code>Security.ApiKey</code>. Чтобы выпустить новый, очистите значение и перезапустите игру.</p>
    <div class="secret"><span class="muted">Ключ API</span><code id="keyShown">••••••••••••</code>
      <button class="btn" id="keyToggle">Показать</button><button class="btn" data-copy="${esc(apiKey)}">Копировать</button></div>
    ${overlayUrl ? `<p>Ключ оверлея открывает только ленту событий — его безопасно вставлять в OBS. Настройки оверлея — в разделе «Оверлей».</p>
    <div class="secret"><span class="muted">Оверлей для OBS</span><code>${esc(overlayUrl)}</code><button class="btn" data-copy="${esc(overlayUrl)}">Копировать</button></div>` : ""}

    <h2>Формат запроса</h2>
    <p>Каждое событие — <code>POST /api/&lt;категория&gt;/&lt;событие&gt;</code> с ключом в заголовке <code>X-Api-Key</code> (или <code>?key=</code> в адресе) и JSON-объектом в теле. Тело можно оставить пустым <code>{}</code>.</p>
    <table><thead><tr><th>Поле</th><th>Зачем</th></tr></thead><tbody>
      <tr><td><code>playerName</code></td><td>Игрок, на котором выполнить событие. Без него — свой персонаж. На выделенном сервере обязателен. Чужим игрокам — только если сервер разрешает (AllowCrossPlayer).</td></tr>
      <tr><td><code>source</code></td><td>Кто вызвал: <code>user</code>, <code>amount</code>, <code>currency</code>, <code>platform</code>, <code>message</code>. Необязательно, но без него зритель не попадёт в статистику и оверлей.</td></tr>
      <tr><td>параметры события</td><td>Свои у каждого события — смотрите в разделе «События».</td></tr>
    </tbody></table>

    <h2>Ответ</h2>
    <pre>{"ok": true, "id": "1a-3f2c", "data": { ... }}
{"ok": false, "id": "1b-77e0", "error": {"code": "cooldown", "message": "...", "details": {"retryAfter": 12.5}}}</pre>
    <table><thead><tr><th>Код</th><th class="num">HTTP</th><th>Что значит</th></tr></thead>
      <tbody>${ERRORS.map(([c, h, d]) => `<tr><td><code>${c}</code></td><td class="num">${h}</td><td>${esc(d)}</td></tr>`).join("")}</tbody></table>

    <h2>Пример вызова</h2>
    <div class="row"><label for="exAction" class="muted">Событие</label>
      <select id="exAction">${visible.map(x => `<option value="${esc(x.id)}" ${x.id === a?.id ? "selected" : ""}>${esc(x.title)} (${esc(x.id)})</option>`).join("")}</select></div>
    <div class="tabs" role="tablist">
      ${[["curl", "curl"], ["powershell", "PowerShell"], ["streamerbot", "Streamer.bot (C#)"]].map(([k, t]) => `<button role="tab" data-tab="${k}" aria-selected="${k === exampleTab}">${t}</button>`).join("")}
    </div>
    <pre id="exCode">${esc(ex[exampleTab])}</pre>
    <button class="btn" data-copy-from="exCode">Копировать</button>

    <h2>Streamer.bot</h2>
    <p>Один раз настраиваем общий код, дальше на каждую награду или донат — своё действие из двух шагов.</p>
    <ol class="steps">
      <li><b>Сохраните ключ.</b> Действие с подшагом <i>Core → Globals → Global (Set)</i>: имя <code>valheimApiKey</code>, значение — ключ API, флажок <i>Persisted</i>. Запустите его один раз вручную.</li>
      <li><b>Создайте действие «Valheim: вызвать».</b> Подшаг <i>Core → C# → Execute C# Code</i>, вставьте код с вкладки «Streamer.bot (C#)» выше. На вкладке <i>References</i> добавьте <code>System.Net.Http.dll</code>, нажмите <i>Compile</i>. Адрес <code>${esc(lanUrl)}</code> уже подставлен.</li>
      <li><b>Сделайте действие на каждое событие.</b> Например «Valheim: золотой дождь»: подшаг <i>Core → Arguments → Set Argument</i> с именем <code>valheimAction</code> и значением <code>spawn/golden-rain</code>, затем <i>Core → Actions → Run Action</i> → «Valheim: вызвать». Параметры события передайте аргументом <code>valheimBody</code>, например <code>{"count": 12}</code>.</li>
      <li><b>Повесьте триггер.</b> Награда за баллы канала, cheer, донат — что угодно. Имя, сумма, валюта и сообщение подхватятся сами для Twitch (<code>user</code>, <code>bits</code>), DonationAlerts (<code>daUsername</code>, <code>daAmount</code>, <code>daCurrency</code>, <code>daMessage</code>) и Donatty (<code>donatty.donation.*</code>). DonationAlerts и Donatty подключаются сторонними интеграциями: у DonationAlerts триггер <i>Custom → DonationAlerts → DA: Any donation</i>, у Donatty — действие с именем <code>DonattyHandler_Default</code> (или <code>DonattyHandler_&lt;сумма&gt;</code>).</li>
      <li><b>Рулетка</b> вызывается так же: <code>valheimAction</code> = <code>roulette/default/spin</code>. Ответ содержит выпавшее событие (<code>title</code>) — его удобно сразу написать в чат.</li>
      <li><b>Проверьте.</b> Нажмите <i>Test Trigger</i> и посмотрите «Сагу» на вкладке «Обзор». Ответ мода лежит в аргументе <code>valheimResult</code> — его можно отправить в чат.</li>
    </ol>
    <p class="muted">Полное описание всех событий в машинном виде — <a href="/api/_meta/openapi?key=${encodeURIComponent(apiKey)}" target="_blank">OpenAPI</a> (подходит для Postman и генераторов клиентов).</p>`;
}

$("#connectBody").addEventListener("click", async e => {
  if (e.target.id === "keyToggle") {
    const shown = $("#keyShown").textContent !== "••••••••••••";
    $("#keyShown").textContent = shown ? "••••••••••••" : apiKey;
    e.target.textContent = shown ? "Показать" : "Скрыть";
  }
  if (e.target.dataset.tab) { exampleTab = e.target.dataset.tab; renderConnect(); }
  const text = e.target.dataset.copy ?? (e.target.dataset.copyFrom ? $("#" + e.target.dataset.copyFrom).textContent : null);
  if (text != null) {
    try { await navigator.clipboard.writeText(text); toast("Скопировано"); }
    catch { toast("Браузер не дал скопировать — выделите текст вручную"); }
  }
});
$("#connectBody").addEventListener("change", e => {
  if (e.target.id === "exAction") { exampleAction = e.target.value; renderConnect(); }
});

// ───────────────────────────────────────── рулетки

const ANIMATION = { wheel: "Колесо", slot: "Слот-барабан", cards: "Карты" };
let roulettes = [];
let rouletteSel = null;
let rouletteDirty = false;

async function loadRoulettes() {
  const r = await api("_meta/roulettes");
  if (!r.ok) { $("#rouletteEditor").innerHTML = `<p class="empty">${esc(r.error?.message)}</p>`; return; }
  roulettes = r.data.roulettes.map(x => ({ ...x, items: x.items.map(i => ({ action: i.action, weight: i.weight, label: i.label || "", args: i.args })) }));
  rouletteDirty = false;
  if (!roulettes.some(x => x.id === rouletteSel)) rouletteSel = roulettes[0]?.id ?? null;
  renderRoulettes();
}

function currentRoulette() { return roulettes.find(x => x.id === rouletteSel); }
function markDirty() { rouletteDirty = true; const d = $("#rouletteDirty"); if (d) d.hidden = false; }

function renderRoulettes() {
  $("#rouletteTabs").innerHTML = roulettes.map(r =>
    `<button class="chip" data-roulette="${esc(r.id)}" aria-pressed="${r.id === rouletteSel}">${esc(r.title)}</button>`).join("")
    + `<button class="chip" id="rouletteNew">+ новая рулетка</button>`;
  const r = currentRoulette();
  if (!r) { $("#rouletteEditor").innerHTML = `<p class="empty">Рулеток нет. Создайте первую.</p>`; return; }

  const pool = actions.filter(a => !a.hidden);
  const byId = Object.fromEntries(actions.map(a => [a.id, a]));
  const total = r.items.reduce((s, i) => s + (i.weight > 0 && byId[i.action] ? +i.weight : 0), 0);
  const url = (baseUrls().lan[0] || baseUrls().here) + `/api/roulette/${r.id}/spin`;

  $("#rouletteEditor").innerHTML = `
    <div class="form">
      <label for="rTitle">Название</label><input id="rTitle" data-field="title" value="${esc(r.title)}"><span class="hint">Показывается на оверлее.</span>
      <label for="rId">Id</label><input id="rId" data-field="id" value="${esc(r.id)}"><span class="hint">Часть адреса: латиница, цифры, - и _.</span>
      <label for="rAnim">Анимация</label><select id="rAnim" data-field="animation">${Object.entries(ANIMATION).map(([k, t]) =>
        `<option value="${k}" ${k === r.animation ? "selected" : ""}>${t}</option>`).join("")}</select><span></span>
      <label for="rSpin">Длительность, с</label><input id="rSpin" type="number" min="0" max="30" step="0.5" data-field="spinSeconds" value="${r.spinSeconds}"><span class="hint">0 — без анимации, событие сразу.</span>
      <label for="rCd">Перезарядка, с</label><input id="rCd" type="number" min="0" step="1" data-field="cooldown" value="${r.cooldown}"><span class="hint">Пока идёт, прокрутка отвечает ошибкой cooldown.</span>
      <label for="rNr">Без повторов</label><input id="rNr" type="number" min="0" max="20" step="1" data-field="noRepeat" value="${r.noRepeat}"><span class="hint">Сколько последних выпавших событий не повторять.</span>
    </div>

    <table class="items">
      <thead><tr><th>Событие</th><th class="num">Вес</th><th>Шанс</th><th>Подпись</th><th>Параметры</th><th></th></tr></thead>
      <tbody>${r.items.map((it, i) => {
        const a = byId[it.action];
        const pct = a && it.weight > 0 && total > 0 ? it.weight / total * 100 : 0;
        return `<tr class="impact-${a?.impact || "neutral"}${pct ? "" : " off"}" data-item="${i}">
          <td><select data-item-field="action" aria-label="Событие">${a ? "" : `<option selected>${esc(it.action)} — нет такого</option>`}
            ${pool.map(p => `<option value="${esc(p.id)}" ${p.id === it.action ? "selected" : ""}>${esc(p.title)}</option>`).join("")}</select></td>
          <td class="num"><input class="w" type="number" min="0" max="1000" step="1" data-item-field="weight" value="${it.weight}" aria-label="Вес"></td>
          <td class="pct"><span>${pct ? pct.toFixed(pct < 10 ? 1 : 0) + "%" : "—"}</span><span class="bar" style="width:${Math.max(2, pct)}px"></span></td>
          <td><input class="lbl" data-item-field="label" value="${esc(it.label)}" placeholder="${esc(a?.title || "")}" aria-label="Подпись"></td>
          <td>${a?.params?.length ? `<details ${it.args ? "open" : ""}><summary>${it.args ? "заданы" : "по умолчанию"}</summary>
            <textarea data-item-field="args" placeholder='{"${esc(a.params[0].name)}": ...}'>${it.args ? esc(JSON.stringify(it.args)) : ""}</textarea></details>` : `<span class="muted small">нет</span>`}</td>
          <td><button class="iconbtn" data-remove="${i}" title="Убрать из рулетки" aria-label="Убрать">×</button></td>
        </tr>`;
      }).join("")}</tbody>
    </table>
    ${r.items.length ? "" : `<p class="empty">В рулетке пока нет событий.</p>`}
    <div class="row" style="margin-top:10px">
      <button class="btn" id="rAdd">Добавить событие</button>
      <button class="btn" id="rAddSafe">Добавить все «для рулетки»</button>
    </div>

    <h2>Вызов</h2>
    <pre>POST ${esc(url)}
X-Api-Key: …
{"source": {"user": "Odin", "amount": 100, "currency": "RUB"}}

→ {"ok": true, "data": {"winner": "spawn/golden-rain", "title": "Золотой дождь", "queued": 1, ...}}</pre>
    <p class="small muted">В Streamer.bot — то же действие «Valheim: вызвать», что и для событий, с <code>valheimAction</code> = <code>roulette/${esc(r.id)}/spin</code>. Чтобы ответить после срабатывания события, добавьте в тело <code>"wait": true</code>.</p>

    <div class="sticky-actions row">
      <button class="btn primary" id="rSave">Сохранить</button>
      <button class="btn" id="rPreview" title="Анимация на оверлее, событие не выполняется">Проверить анимацию</button>
      <button class="btn" id="rSpinNow" title="Настоящая прокрутка: событие выполнится">Крутить</button>
      <span class="dirty" id="rouletteDirty" ${rouletteDirty ? "" : "hidden"}>есть несохранённые изменения</span>
      <button class="btn" id="rDelete" style="margin-left:auto">Удалить рулетку</button>
    </div>`;
}

$("#rouletteTabs").addEventListener("click", e => {
  const id = e.target.dataset.roulette;
  if (id) { rouletteSel = id; renderRoulettes(); }
  if (e.target.id === "rouletteNew") {
    let n = 1; while (roulettes.some(r => r.id === "roulette-" + n)) n++;
    roulettes.push({ id: "roulette-" + n, title: "Новая рулетка", animation: "wheel", spinSeconds: 6, cooldown: 0, noRepeat: 1, items: [] });
    rouletteSel = "roulette-" + n;
    markDirty();
    renderRoulettes();
  }
});

$("#rouletteEditor").addEventListener("change", e => {
  const r = currentRoulette();
  const f = e.target.dataset.field;
  if (f) {
    r[f] = e.target.type === "number" ? +e.target.value : e.target.value;
    if (f === "id") rouletteSel = r.id;
    markDirty();
    if (f === "title" || f === "id") renderRoulettes();
    return;
  }
  const row = e.target.closest("[data-item]");
  const itf = e.target.dataset.itemField;
  if (!row || !itf) return;
  const it = r.items[+row.dataset.item];
  if (itf === "args") {
    const text = e.target.value.trim();
    try { it.args = text ? JSON.parse(text) : null; e.target.setCustomValidity(""); }
    catch { e.target.setCustomValidity("Не JSON"); e.target.reportValidity(); return; }
  } else it[itf] = itf === "weight" ? +e.target.value : e.target.value;
  if (itf === "action") it.args = null;
  markDirty();
  renderRoulettes();
});

$("#rouletteEditor").addEventListener("click", async e => {
  const r = currentRoulette();
  const t = e.target;
  if (t.dataset.remove != null) { r.items.splice(+t.dataset.remove, 1); markDirty(); renderRoulettes(); return; }
  if (t.id === "rAdd") {
    const first = actions.find(a => !a.hidden && a.roulette && !r.items.some(i => i.action === a.id)) || actions.find(a => !a.hidden);
    r.items.push({ action: first.id, weight: 1, label: "", args: null }); markDirty(); renderRoulettes();
  }
  if (t.id === "rAddSafe") {
    const added = actions.filter(a => a.roulette && !a.hidden && !r.items.some(i => i.action === a.id));
    added.forEach(a => r.items.push({ action: a.id, weight: 1, label: "", args: null }));
    toast(added.length ? `Добавлено событий: ${added.length}` : "Все события «для рулетки» уже в ней");
    if (added.length) { markDirty(); renderRoulettes(); }
  }
  if (t.id === "rSave") await saveRoulettes();
  if (t.id === "rDelete") {
    if (!confirm(`Удалить рулетку «${r.title}»? Бот, который её вызывает, начнёт получать ошибку unknown_action.`)) return;
    roulettes = roulettes.filter(x => x !== r);
    rouletteSel = roulettes[0]?.id ?? null;
    await saveRoulettes();
  }
  if (t.id === "rPreview" || t.id === "rSpinNow") {
    if (rouletteDirty && !(await saveRoulettes())) return;
    const user = $("#runUser").value.trim();
    const res = await api(`roulette/${r.id}/${t.id === "rPreview" ? "preview" : "spin"}`,
      user ? { source: { user, platform: "ui" } } : {});
    toast(res.ok ? `Выпало: ${res.data.title}${t.id === "rPreview" ? " (без выполнения)" : ""}` : `${res.error.code}: ${res.error.message}`);
  }
});

async function saveRoulettes() {
  const res = await api("_meta/roulettes", { roulettes: roulettes.map(({ id, title, animation, spinSeconds, cooldown, noRepeat, items }) =>
    ({ id, title, animation, spinSeconds, cooldown, noRepeat, items: items.map(i => ({ action: i.action, weight: i.weight, label: i.label || null, args: i.args || null })) })) });
  if (!res.ok) { toast(res.error.message); return false; }
  toast("Рулетки сохранены");
  roulettes = res.data.roulettes.map(x => ({ ...x, items: x.items.map(i => ({ action: i.action, weight: i.weight, label: i.label || "", args: i.args })) }));
  rouletteDirty = false;
  renderRoulettes();
  return true;
}

window.addEventListener("beforeunload", e => { if (rouletteDirty) { e.preventDefault(); e.returnValue = ""; } });

// ───────────────────────────────────────── оверлей

const POSITION = {
  "top-left": "сверху слева", "top-center": "сверху по центру", "top-right": "сверху справа",
  "bottom-left": "снизу слева", "bottom-center": "снизу по центру", "bottom-right": "снизу справа", center: "по центру",
};
let overlay = null;

async function loadOverlay() {
  const r = await api("_meta/overlay");
  if (!r.ok) return;
  overlay = r.data;
  renderOverlay();
}

function overlayLink() {
  const key = status?.keys?.overlay;
  return key ? `${baseUrls().lan[0] || baseUrls().here}/overlay?key=${key}` : null;
}

function renderOverlay() {
  const link = overlayLink();
  $("#overlayUrl").innerHTML = link
    ? `<div class="secret"><span class="muted">Адрес для OBS</span><code>${esc(link)}</code><button class="btn" type="button" data-copy="${esc(link)}">Копировать</button></div>
       <p class="small muted">В адресе ключ оверлея: он только показывает события и ничего не запускает. Параметры <code>&amp;position=</code>, <code>&amp;scale=</code> и <code>&amp;sound=0</code> в адресе важнее настроек ниже — так можно держать два источника с разной раскладкой.</p>`
    : `<p class="empty">Нет ключа оверлея — проверьте Security.OverlayKey в конфиге.</p>`;

  const o = overlay;
  const sel = (id, val) => `<select id="${id}" data-o="${id}">${Object.entries(POSITION).map(([k, t]) => `<option value="${k}" ${k === val ? "selected" : ""}>${t}</option>`).join("")}</select>`;
  const chk = (id, label) => `<label><input type="checkbox" data-o="${id}" ${o[id] ? "checked" : ""}> ${label}</label>`;
  $("#overlayForm").innerHTML = `
    <fieldset><legend>Уведомления</legend>
      <div class="form" style="grid-template-columns:max-content 1fr;margin:0 0 10px">
        <label for="position">Где</label>${sel("position", o.position)}
        <label for="duration">Сколько висит, с</label><input id="duration" type="number" min="2" max="60" step="1" data-o="duration" value="${o.duration}">
        <label for="maxVisible">Сразу на экране</label><input id="maxVisible" type="number" min="1" max="10" step="1" data-o="maxVisible" value="${o.maxVisible}">
        <label for="scale">Масштаб</label><input id="scale" type="number" min="0.4" max="3" step="0.1" data-o="scale" value="${o.scale}">
      </div>
      <div class="checks">
        ${["good", "bad", "chaos", "neutral"].map(k => `<label class="impact-${k}"><input type="checkbox" data-impact-o="${k}" ${o.impacts.includes(k) ? "checked" : ""}> <span class="tag">${IMPACT[k]}</span></label>`).join("")}
        ${chk("showDeaths", "смерти персонажа")}
        ${chk("showFailed", "несработавшие события (с причиной)")}
        ${chk("showMessage", "сообщение зрителя")}
      </div>
    </fieldset>
    <fieldset><legend>Не показывать</legend>
      <textarea data-o="exclude" rows="3" placeholder="По одному id в строке, например&#10;environment/*&#10;spawn/golden-rain">${esc((o.exclude || []).join("\n"))}</textarea>
    </fieldset>
    <fieldset><legend>Рулетка</legend>
      <div class="checks">${chk("roulette", "показывать анимацию рулеток")}</div>
      <div class="form" style="grid-template-columns:max-content 1fr;margin:10px 0 0">
        <label for="roulettePosition">Где</label>${sel("roulettePosition", o.roulettePosition)}
      </div>
    </fieldset>
    <fieldset><legend>Звук</legend>
      <div class="checks">${chk("sound", "звук уведомлений и рулетки")}</div>
      <div class="form" style="grid-template-columns:max-content 1fr;margin:10px 0 0">
        <label for="volume">Громкость</label><input id="volume" type="range" min="0" max="1" step="0.05" data-o="volume" value="${o.volume}">
      </div>
    </fieldset>
    <button class="btn primary" type="submit">Сохранить</button>`;

  const box = $("#overlayPreview");
  const key = status?.keys?.overlay;
  if (key && !box.querySelector("iframe")) {
    box.innerHTML = `<iframe title="Предпросмотр оверлея" src="/overlay?key=${encodeURIComponent(key)}&sound=0"></iframe>`;
    fitPreview();
  }
}

function fitPreview() {
  const box = $("#overlayPreview"), f = box.querySelector("iframe");
  if (f) f.style.transform = `scale(${box.clientWidth / 1920})`;
}
window.addEventListener("resize", fitPreview);

$("#overlayForm").addEventListener("submit", async e => {
  e.preventDefault();
  const o = { ...overlay };
  $$("[data-o]", e.target).forEach(el => {
    const k = el.dataset.o;
    o[k] = el.type === "checkbox" ? el.checked
      : el.type === "number" || el.type === "range" ? +el.value
      : k === "exclude" ? el.value.split(/\r?\n/).map(x => x.trim()).filter(Boolean)
      : el.value;
  });
  o.impacts = $$("[data-impact-o]", e.target).filter(x => x.checked).map(x => x.dataset.impactO);
  const r = await api("_meta/overlay", o);
  if (!r.ok) return toast(r.error.message);
  overlay = r.data;
  toast("Настройки оверлея сохранены");
});
$("#overlayTest").addEventListener("click", async () => {
  const r = await api("_meta/overlay/test", {});
  if (!r.ok) toast(r.error.message);
});
$("#overlayUrl").addEventListener("click", async e => {
  if (e.target.dataset.copy == null) return;
  try { await navigator.clipboard.writeText(e.target.dataset.copy); toast("Скопировано"); }
  catch { toast("Браузер не дал скопировать — выделите текст вручную"); }
});

// ───────────────────────────────────────── запуск

async function boot() {
  if (!(await loadStatus())) return;
  await loadActions();
  const [ev, lg] = await Promise.all([api("_meta/events?limit=500"), api("_meta/log?limit=500")]);
  if (ev.ok) addEntries(ev.data.events, false);
  if (lg.ok) addLog(lg.data.lines);
  openStream();
  if (!$("#page-connect").hidden) renderConnect();
  if (!$("#page-roulette").hidden) loadRoulettes();
  if (!$("#page-overlay").hidden) loadOverlay();
}

setInterval(() => { if (apiKey) loadStatus(); }, 3000);
setInterval(() => { if (!$("#page-actions").hidden && actions.some(a => a.cooldownLeft > 0)) loadActions(); }, 5000);
show((location.hash || "#overview").slice(1));
boot();
