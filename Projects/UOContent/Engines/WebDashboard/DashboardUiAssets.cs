using System;
using System.Security.Cryptography;
using System.Text;

namespace Server.Engines.WebDashboard;

/// <summary>
/// Self-contained dark gothic UI assets for the opt-in loopback web dashboard.
/// Contains zero external dependencies and never embeds server tokens.
/// </summary>
public static class DashboardUiAssets
{
    private const string InlineScript = """
(function () {
  var statusLine = document.getElementById("statusLine");
  var healthBadge = document.getElementById("healthBadge");
  var healthBody = document.getElementById("healthBody");
  var worldBody = document.getElementById("worldBody");
  var playersBody = document.getElementById("playersBody");
  var dropsBody = document.getElementById("dropsBody");
  var refreshBtn = document.getElementById("refreshBtn");
  var reloadBtn = document.getElementById("reloadBtn");
  var tokenInput = document.getElementById("tokenInput");
  var pollTimer = null;

  function setStatus(msg) { statusLine.textContent = msg; }

  function stopPolling() {
    if (pollTimer) {
      clearInterval(pollTimer);
      pollTimer = null;
    }
  }

  function renderKv(el, pairs) {
    el.textContent = "";
    pairs.forEach(function (pair) {
      var row = document.createElement("div");
      row.className = "kv";
      var k = document.createElement("span");
      k.textContent = pair[0];
      var v = document.createElement("span");
      v.textContent = String(pair[1]);
      row.appendChild(k);
      row.appendChild(v);
      el.appendChild(row);
    });
  }

  function renderTable(tbody, rows, emptyText) {
    tbody.textContent = "";
    if (!rows || rows.length === 0) {
      var tr = document.createElement("tr");
      var td = document.createElement("td");
      td.colSpan = 4;
      td.textContent = emptyText;
      tr.appendChild(td);
      tbody.appendChild(tr);
      return;
    }
    rows.forEach(function (cols) {
      var tr = document.createElement("tr");
      cols.forEach(function (col) {
        var td = document.createElement("td");
        td.textContent = String(col);
        tr.appendChild(td);
      });
      tbody.appendChild(tr);
    });
  }

  async function refreshAll() {
    try {
      var results = await Promise.all([
        fetch("/api/health", { credentials: "same-origin" }),
        fetch("/api/world/status", { credentials: "same-origin" }),
        fetch("/api/players", { credentials: "same-origin" }),
        fetch("/api/drops/recent", { credentials: "same-origin" })
      ]);
      if (results.some(function (r) { return r.status === 401; })) {
        stopPolling();
        healthBadge.className = "badge";
        healthBadge.textContent = "Unauthenticated";
        refreshBtn.disabled = true;
        reloadBtn.disabled = true;
        setStatus("Session expired or not authenticated.");
        return;
      }
      var failed = results.find(function (r) { return !r.ok; });
      if (failed) {
        setStatus("Refresh returned HTTP " + failed.status + "; retrying next cycle.");
        return;
      }
      var health = await results[0].json();
      var world = await results[1].json();
      var players = await results[2].json();
      var drops = await results[3].json();

      healthBadge.className = "badge ok";
      healthBadge.textContent = "ONLINE (" + health.worldState + ")";
      refreshBtn.disabled = false;
      reloadBtn.disabled = Boolean(health.readOnly);

      renderKv(healthBody, [
        ["Status", health.status],
        ["World State", health.worldState],
        ["Uptime (s)", health.uptimeSeconds],
        ["Snapshot Build (ms)", Number(health.snapshotBuildMs).toFixed(3)],
        ["Read-Only Mode", health.readOnly ? "true" : "false"]
      ]);

      renderKv(worldBody, [
        ["Online Players", world.onlinePlayers],
        ["Active Instances", world.activeInstances + " / " + world.instanceSlotCapacity],
        ["Transient Tiles", world.activeTransientTiles],
        ["Codex Profiles", world.codexProfileCount],
        ["Catalog Gen", world.catalogGeneration],
        ["Catalog Counts", world.archetypeCount + "A / " + world.recipeCount + "R / " + world.lootTableCount + "L"],
        ["Managed Heap (MB)", (world.managedMemoryBytes / (1024 * 1024)).toFixed(1)]
      ]);

      renderTable(
        playersBody,
        Array.isArray(players) ? players.map(function (p) { return [p.name, p.map, p.region, p.connectedSeconds + "s"]; }) : [],
        "No online players"
      );

      renderTable(
        dropsBody,
        Array.isArray(drops) ? drops.map(function (d) { return [d.playerName, d.itemName, d.category, d.source]; }) : [],
        "No recent notable drops"
      );
      setStatus("Updated at " + new Date().toLocaleTimeString());
    } catch (err) {
      setStatus("Refresh failed: " + err);
    }
  }

  document.getElementById("authForm").addEventListener("submit", async function (e) {
    e.preventDefault();
    var token = tokenInput.value.trim();
    if (!token) {
      setStatus("Enter token from temp/dashboard.token first.");
      return;
    }
    var res = await fetch("/api/auth/session", {
      method: "POST",
      credentials: "same-origin",
      headers: { "Authorization": "Bearer " + token }
    });
    tokenInput.value = "";
    if (!res.ok) {
      setStatus("Authentication rejected (" + res.status + ").");
      return;
    }
    setStatus("Session cookie established.");
    await refreshAll();
    if (!pollTimer) {
      pollTimer = setInterval(refreshAll, 2000);
    }
  });

  refreshBtn.addEventListener("click", refreshAll);

  reloadBtn.addEventListener("click", async function () {
    setStatus("Requesting data catalog reload...");
    var res = await fetch("/api/admin/reload-data", {
      method: "POST",
      credentials: "same-origin"
    });
    var body = await res.text();
    setStatus("Reload response (" + res.status + "): " + body);
    await refreshAll();
  });
})();
""";

    private static readonly string _scriptSha256 =
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(InlineScript)));

    public static string ContentSecurityPolicy { get; } =
        $"default-src 'none'; style-src 'unsafe-inline'; script-src 'sha256-{_scriptSha256}'; " +
        "connect-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public static string IndexHtml { get; } = $$"""
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Britannia Solo — Loopback Operations Dashboard</title>
<style>
  :root {
    --bg: #0c0a0e;
    --panel: #16121a;
    --border: #3a2d42;
    --gold: #d4af37;
    --gold-dim: #9c7f28;
    --crimson: #8b1e24;
    --text: #e8e0d5;
    --muted: #9a8f9f;
    --ok: #4ea86b;
  }
  * { box-sizing: border-box; }
  body {
    margin: 0;
    background: radial-gradient(circle at top, #1b1521 0%, var(--bg) 65%);
    color: var(--text);
    font-family: Georgia, "Times New Roman", serif;
    min-height: 100vh;
    padding: 24px;
  }
  header {
    display: flex;
    justify-content: space-between;
    align-items: center;
    border-bottom: 1px solid var(--border);
    padding-bottom: 14px;
    margin-bottom: 20px;
  }
  h1 {
    margin: 0;
    font-size: 1.5rem;
    color: var(--gold);
    letter-spacing: 0.06em;
    text-transform: uppercase;
  }
  .badge {
    font-family: monospace;
    font-size: 0.8rem;
    padding: 4px 10px;
    border: 1px solid var(--border);
    background: var(--panel);
    color: var(--muted);
  }
  .badge.ok { border-color: var(--ok); color: var(--ok); }
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
    gap: 16px;
    margin-bottom: 18px;
  }
  .card {
    background: var(--panel);
    border: 1px solid var(--border);
    padding: 16px;
    box-shadow: 0 6px 24px rgba(0, 0, 0, 0.45);
  }
  .card h2 {
    margin: 0 0 12px 0;
    font-size: 1rem;
    color: var(--gold);
    border-bottom: 1px solid #28202f;
    padding-bottom: 6px;
    letter-spacing: 0.04em;
    text-transform: uppercase;
  }
  .kv {
    display: flex;
    justify-content: space-between;
    padding: 4px 0;
    font-family: monospace;
    font-size: 0.88rem;
    border-bottom: 1px dashed #251d2b;
  }
  .kv span:first-child { color: var(--muted); }
  table {
    width: 100%;
    border-collapse: collapse;
    font-family: monospace;
    font-size: 0.85rem;
  }
  th, td {
    text-align: left;
    padding: 6px 8px;
    border-bottom: 1px solid #261e2c;
  }
  th { color: var(--gold-dim); }
  .auth-bar {
    display: flex;
    gap: 10px;
    align-items: center;
    flex-wrap: wrap;
  }
  input[type="password"] {
    flex: 1;
    min-width: 240px;
    padding: 8px 10px;
    background: #0d0a10;
    color: var(--text);
    border: 1px solid var(--border);
    font-family: monospace;
  }
  button {
    padding: 8px 14px;
    background: #241b2c;
    color: var(--gold);
    border: 1px solid var(--gold-dim);
    cursor: pointer;
    font-family: Georgia, serif;
    text-transform: uppercase;
    letter-spacing: 0.05em;
  }
  button:hover:not(:disabled) { background: #31233d; }
  button.danger { border-color: var(--crimson); color: #f0b8bc; }
  button:disabled { opacity: 0.45; cursor: not-allowed; }
  .status-line {
    margin-top: 8px;
    font-family: monospace;
    font-size: 0.82rem;
    color: var(--muted);
  }
</style>
</head>
<body>
<header>
  <h1>Britannia Solo &mdash; Loopback Dashboard</h1>
  <span id="healthBadge" class="badge">Awaiting Auth</span>
</header>

<section class="card" style="margin-bottom: 18px;">
  <h2>Local Session Authentication</h2>
  <form id="authForm" class="auth-bar">
    <input id="tokenInput" type="password" autocomplete="off" placeholder="Paste ephemeral token from temp/dashboard.token">
    <button type="submit">Authenticate</button>
    <button id="refreshBtn" type="button" disabled>Refresh</button>
    <button id="reloadBtn" type="button" class="danger" disabled>Reload Data Catalog</button>
  </form>
  <div id="statusLine" class="status-line">Read token from temp/dashboard.token (0600) to establish an HttpOnly SameSite=Strict session.</div>
</section>

<div class="grid">
  <section class="card">
    <h2>Shard Health</h2>
    <div id="healthBody"></div>
  </section>
  <section class="card">
    <h2>World &amp; Instances</h2>
    <div id="worldBody"></div>
  </section>
</div>

<div class="grid">
  <section class="card">
    <h2>Online Players</h2>
    <table>
      <thead><tr><th>Name</th><th>Map</th><th>Region</th><th>Online</th></tr></thead>
      <tbody id="playersBody"><tr><td colspan="4">Unauthenticated</td></tr></tbody>
    </table>
  </section>
  <section class="card">
    <h2>Recent Notable Drops</h2>
    <table>
      <thead><tr><th>Player</th><th>Item</th><th>Category</th><th>Source</th></tr></thead>
      <tbody id="dropsBody"><tr><td colspan="4">Unauthenticated</td></tr></tbody>
    </table>
  </section>
</div>

<script>{{InlineScript}}</script>
</body>
</html>
""";

    public static ReadOnlyMemory<byte> IndexHtmlBytes { get; } = Encoding.UTF8.GetBytes(IndexHtml);
}
