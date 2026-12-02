(() => {
  "use strict";

  const POLL_INTERVAL_MS = 5000;
  const SLOW_REFRESH_INTERVAL_MS = 60000;
  const STALE_MINUTES = 15; // ハートビート 5 分 × 3
  const OLD_DATA_MINUTES = 10;
  const REPLACE_THRESHOLD_MV = 2200;
  const MIN_ESTIMATE_SPAN_MS = 60 * 60 * 1000; // 推計には最低 1 時間のデータを要求
  const HISTORY_PAGE_SIZE = 50;
  const MAX_HISTORY_LIMIT = 500;
  const STATE_LABELS = { vacant: "空室", occupied: "使用中", unknown: "状態不明" };

  const params = new URLSearchParams(window.location.search);
  const roomId = params.get("room") ?? Object.keys(window.CONFIG.rooms)[0];
  const room = window.CONFIG.rooms[roomId] ?? { name: roomId };

  // --- 簡易アクセス制御（プロトタイプ用） -----------------------------
  const dashboard = document.getElementById("dashboard");
  const accessDenied = document.getElementById("access-denied");
  if (window.CONFIG.adminKey && params.get("key") !== window.CONFIG.adminKey) {
    accessDenied.hidden = false;
    return;
  }
  dashboard.hidden = false;

  const badge = document.getElementById("state-badge");
  const currentRoom = document.getElementById("current-room");
  const currentUpdatedAt = document.getElementById("current-updated-at");
  const batteryValue = document.getElementById("battery-value");
  const batteryBadge = document.getElementById("battery-badge");
  const batteryEstimate = document.getElementById("battery-estimate");
  const historyBody = document.getElementById("history-body");
  const historyMore = document.getElementById("history-more");
  const lastReceived = document.getElementById("last-received");
  const aliveBadge = document.getElementById("alive-badge");
  const chartCanvas = document.getElementById("battery-chart");
  const exportCsv = document.getElementById("export-csv");
  const exportJson = document.getElementById("export-json");
  const periodButtons = Array.from(document.querySelectorAll("[data-hours]"));

  let chart = null;
  let currentHours = Number(periodButtons.find((b) => b.classList.contains("is-active"))?.dataset.hours ?? 24);
  let historyLimit = HISTORY_PAGE_SIZE;
  let latestBatteryMv = null;

  function formatDateTime(value) {
    if (!value) {
      return "-";
    }

    const date = new Date(value);
    if (Number.isNaN(date.getTime())) {
      return "-";
    }

    const pad = (n) => String(n).padStart(2, "0");
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
  }

  function setBadge(element, label, variant) {
    element.textContent = label;
    element.dataset.variant = variant;
  }

  function setState(state) {
    const normalized = state === "vacant" || state === "occupied" ? state : "unknown";
    setBadge(badge, STATE_LABELS[normalized], normalized);
  }

  function setBattery(mv) {
    latestBatteryMv = typeof mv === "number" ? mv : null;

    if (latestBatteryMv === null) {
      batteryValue.textContent = "-";
      setBadge(batteryBadge, "不明", "unknown");
      return;
    }

    batteryValue.textContent = `${latestBatteryMv.toLocaleString("ja-JP")} mV`;

    if (latestBatteryMv >= 2500) {
      setBadge(batteryBadge, "正常", "ok");
    } else if (latestBatteryMv >= REPLACE_THRESHOLD_MV) {
      setBadge(batteryBadge, "注意", "warning");
    } else {
      setBadge(batteryBadge, "交換推奨", "danger");
    }
  }

  function renderHistory(items) {
    historyBody.replaceChildren();

    if (!Array.isArray(items) || items.length === 0) {
      const row = document.createElement("tr");
      const cell = document.createElement("td");
      cell.colSpan = 2;
      cell.textContent = "データがありません";
      row.append(cell);
      historyBody.append(row);
      return;
    }

    for (const item of items) {
      const row = document.createElement("tr");
      const time = document.createElement("td");
      const state = document.createElement("td");
      time.textContent = formatDateTime(item.changed_at);
      state.textContent = STATE_LABELS[item.state] ?? item.state;
      row.append(time, state);
      historyBody.append(row);
    }
  }

  function renderChart(items) {
    if (!window.Chart || !Array.isArray(items)) {
      return;
    }

    const points = items
      .filter((item) => typeof item.battery_mv === "number")
      .map((item) => ({ x: formatDateTime(item.received_at), y: item.battery_mv }));

    if (chart) {
      chart.data.labels = points.map((point) => point.x);
      chart.data.datasets[0].data = points.map((point) => point.y);
      chart.update();
      return;
    }

    chart = new window.Chart(chartCanvas, {
      type: "line",
      data: {
        labels: points.map((point) => point.x),
        datasets: [
          {
            label: "電源電圧 [mV]",
            data: points.map((point) => point.y),
            borderColor: "#1565C0",
            backgroundColor: "rgba(21, 101, 192, 0.15)",
            tension: 0.2,
          },
        ],
      },
      options: {
        responsive: true,
        scales: {
          y: { title: { display: true, text: "mV" } },
        },
        animation: false,
      },
    });
  }

  /** 最小二乗法で電圧の低下傾向から交換目安（日数）を簡易推計する。 */
  function estimateDays(items) {
    const points = items
      .filter((item) => typeof item.battery_mv === "number" && item.received_at)
      .map((item) => ({ t: new Date(item.received_at).getTime(), mv: item.battery_mv }))
      .filter((point) => Number.isFinite(point.t));

    if (points.length < 2) {
      return null;
    }

    const span = points[points.length - 1].t - points[0].t;
    if (span < MIN_ESTIMATE_SPAN_MS) {
      return null; // 短時間のデータでは傾向が安定しない
    }

    const n = points.length;
    const meanT = points.reduce((sum, p) => sum + p.t, 0) / n;
    const meanV = points.reduce((sum, p) => sum + p.mv, 0) / n;

    let numerator = 0;
    let denominator = 0;
    for (const point of points) {
      const dt = point.t - meanT;
      numerator += dt * (point.mv - meanV);
      denominator += dt * dt;
    }

    if (denominator === 0) {
      return null;
    }

    const slopePerMs = numerator / denominator;
    if (slopePerMs >= 0) {
      return null; // 低下傾向なし
    }

    const current = points[points.length - 1].mv;
    const msToThreshold = (current - REPLACE_THRESHOLD_MV) / -slopePerMs;
    if (!Number.isFinite(msToThreshold) || msToThreshold <= 0) {
      return 0;
    }

    return msToThreshold / (24 * 60 * 60 * 1000);
  }

  function renderEstimate(items) {
    if (latestBatteryMv !== null && latestBatteryMv <= REPLACE_THRESHOLD_MV) {
      batteryEstimate.textContent = "交換時期です（簡易推計）";
      return;
    }

    const days = estimateDays(items ?? []);
    if (days === null) {
      batteryEstimate.textContent = "交換目安：推計できません（データ不足または低下傾向なし）";
      return;
    }

    if (days > 365) {
      batteryEstimate.textContent = "交換目安：1 年以上（簡易推計）";
      return;
    }

    batteryEstimate.textContent = `交換目安：約 ${Math.round(days)} 日（簡易推計）`;
  }

  function updateExportLinks() {
    const base = `${window.CONFIG.apiBase}/export?room_id=${encodeURIComponent(roomId)}&hours=${currentHours}`;
    exportCsv.href = `${base}&format=csv`;
    exportJson.href = `${base}&format=json`;
  }

  async function fetchJson(path) {
    const response = await fetch(`${window.CONFIG.apiBase}${path}`, { cache: "no-store" });
    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }
    return response.json();
  }

  async function refreshState() {
    try {
      const state = await fetchJson(`/state?room_id=${encodeURIComponent(roomId)}`);
      setState(state.state);
      currentRoom.textContent = room.name;
      currentUpdatedAt.textContent = formatDateTime(state.updated_at);
      setBattery(state.battery_mv);

      const received = state.last_received_at ? new Date(state.last_received_at) : null;
      const stale = !received || Date.now() - received.getTime() > STALE_MINUTES * 60 * 1000;
      lastReceived.textContent = formatDateTime(state.last_received_at);
      setBadge(aliveBadge, stale ? "途絶" : "正常", stale ? "danger" : "ok");

      const updatedText = formatDateTime(state.updated_at);
      const old = state.updated_at && Date.now() - new Date(state.updated_at).getTime() > OLD_DATA_MINUTES * 60 * 1000;
      currentUpdatedAt.textContent = old ? `${updatedText}（更新が古い可能性）` : updatedText;
    } catch (error) {
      console.error("現在状態の取得に失敗しました。", error);
      setState("unknown");
      setBadge(aliveBadge, "不明", "unknown");
    }
  }

  async function refreshHistory() {
    try {
      const history = await fetchJson(`/history?room_id=${encodeURIComponent(roomId)}&limit=${historyLimit}`);
      renderHistory(history.items);
      historyMore.disabled = !Array.isArray(history.items) || history.items.length < historyLimit || historyLimit >= MAX_HISTORY_LIMIT;
    } catch (error) {
      console.error("履歴の取得に失敗しました。", error);
      historyMore.disabled = true;
    }
  }

  async function refreshTelemetry() {
    try {
      const telemetry = await fetchJson(`/telemetry?room_id=${encodeURIComponent(roomId)}&hours=${currentHours}`);
      renderChart(telemetry.items);
      renderEstimate(telemetry.items);
    } catch (error) {
      console.error("テレメトリの取得に失敗しました。", error);
      renderEstimate([]);
    }
  }

  periodButtons.forEach((button) => {
    button.addEventListener("click", () => {
      currentHours = Number(button.dataset.hours);
      periodButtons.forEach((b) => b.classList.toggle("is-active", b === button));
      updateExportLinks();
      refreshTelemetry();
    });
  });

  historyMore.addEventListener("click", () => {
    historyLimit = Math.min(historyLimit + HISTORY_PAGE_SIZE, MAX_HISTORY_LIMIT);
    refreshHistory();
  });

  updateExportLinks();
  refreshState();
  refreshHistory();
  refreshTelemetry();

  window.setInterval(refreshState, POLL_INTERVAL_MS);
  window.setInterval(() => {
    refreshHistory();
    refreshTelemetry();
  }, SLOW_REFRESH_INTERVAL_MS);
})();
