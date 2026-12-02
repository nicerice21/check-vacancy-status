(() => {
  "use strict";

  const POLL_INTERVAL_MS = 5000;
  const STALE_MINUTES = 15; // ハートビート 5 分 × 3
  const STATE_LABELS = { vacant: "空室", occupied: "使用中", unknown: "状態不明" };

  const roomId = Object.keys(window.CONFIG.rooms)[0];
  const room = window.CONFIG.rooms[roomId] ?? { name: roomId };

  const badge = document.getElementById("state-badge");
  const currentRoom = document.getElementById("current-room");
  const currentUpdatedAt = document.getElementById("current-updated-at");
  const batteryValue = document.getElementById("battery-value");
  const batteryBadge = document.getElementById("battery-badge");
  const historyBody = document.getElementById("history-body");
  const lastReceived = document.getElementById("last-received");
  const aliveBadge = document.getElementById("alive-badge");
  const chartCanvas = document.getElementById("battery-chart");

  let chart = null;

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
    if (typeof mv !== "number") {
      batteryValue.textContent = "-";
      setBadge(batteryBadge, "不明", "unknown");
      return;
    }

    batteryValue.textContent = `${mv.toLocaleString("ja-JP")} mV`;

    if (mv >= 2500) {
      setBadge(batteryBadge, "正常", "ok");
    } else if (mv >= 2200) {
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
      },
    });
  }

  async function fetchJson(path) {
    const response = await fetch(`${window.CONFIG.apiBase}${path}`, { cache: "no-store" });
    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }
    return response.json();
  }

  async function refresh() {
    try {
      const state = await fetchJson(`/state?room_id=${encodeURIComponent(roomId)}`);
      setState(state.state);
      currentRoom.textContent = room.name;
      currentUpdatedAt.textContent = formatDateTime(state.updated_at);
      setBattery(state.battery_mv);

      const received = state.last_received_at ? new Date(state.last_received_at) : null;
      lastReceived.textContent = formatDateTime(state.last_received_at);
      const stale = !received || Date.now() - received.getTime() > STALE_MINUTES * 60 * 1000;
      setBadge(aliveBadge, stale ? "途絶" : "正常", stale ? "danger" : "ok");
    } catch (error) {
      console.error("現在状態の取得に失敗しました。", error);
      setState("unknown");
      setBadge(aliveBadge, "不明", "unknown");
    }

    try {
      const history = await fetchJson(`/history?room_id=${encodeURIComponent(roomId)}&limit=50`);
      renderHistory(history.items);
    } catch (error) {
      console.error("履歴の取得に失敗しました。", error);
    }

    try {
      const telemetry = await fetchJson(`/telemetry?room_id=${encodeURIComponent(roomId)}&hours=24`);
      renderChart(telemetry.items);
    } catch (error) {
      console.error("テレメトリの取得に失敗しました。", error);
    }
  }

  refresh();
  window.setInterval(refresh, POLL_INTERVAL_MS);
})();
