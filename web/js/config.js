// WebUI の設定。詳細設計書 §7.2 に対応する。
window.CONFIG = {
  // ローカル開発時の Azure Functions 既定ポート。デプロイ時に書き換える。
  apiBase: "http://localhost:7071/api",
  rooms: {
    "room-A": { name: "会議室A" },
  },
};
