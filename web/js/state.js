(() => {
  "use strict";

  const POLL_INTERVAL_MS = 5000;
  const OLD_DATA_MINUTES = 10;
  const STATE_LABELS = { vacant: "空室", occupied: "使用中", unknown: "状態不明" };

  const params = new URLSearchParams(window.location.search);
  const roomId = params.get("room") ?? Object.keys(window.CONFIG.rooms)[0];
  const room = window.CONFIG.rooms[roomId] ?? { name: roomId };

  const card = document.getElementById("state-card");
  const stateText = document.getElementById("state-text");
  const roomName = document.getElementById("room-name");
  const updatedAt = document.getElementById("updated-at");
  const staleNote = document.getElementById("stale-note");
  const errorMessage = document.getElementById("error-message");

  function setState(state) {
    const normalized = state === "vacant" || state === "occupied" ? state : "unknown";
    card.dataset.state = normalized;
    stateText.textContent = STATE_LABELS[normalized];
  }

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

  function isStale(value) {
    const date = value ? new Date(value) : null;
    if (!date || Number.isNaN(date.getTime())) {
      return false;
    }
    return Date.now() - date.getTime() > OLD_DATA_MINUTES * 60 * 1000;
  }

  async function poll() {
    try {
      const response = await fetch(
        `${window.CONFIG.apiBase}/state?room_id=${encodeURIComponent(roomId)}`,
        { cache: "no-store" },
      );

      if (!response.ok) {
        throw new Error(`HTTP ${response.status}`);
      }

      const data = await response.json();
      setState(data.state);
      updatedAt.textContent = formatDateTime(data.updated_at);
      updatedAt.dateTime = data.updated_at ?? "";
      staleNote.hidden = !isStale(data.updated_at);
      errorMessage.hidden = true;
    } catch (error) {
      // 仕様書 §5.2: 取得できない場合はグレーの「状態不明」を表示する。
      console.error("状態の取得に失敗しました。", error);
      setState("unknown");
      staleNote.hidden = true;
      errorMessage.hidden = false;
    }
  }

  roomName.textContent = room.name;
  poll();
  window.setInterval(poll, POLL_INTERVAL_MS);
})();
