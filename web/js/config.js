// WebUI の設定。詳細設計書 §7.2 に対応する。
window.CONFIG = {
  // ローカル開発時の Azure Functions 既定ポート。
  // デプロイ後は Functions の URL（例: https://<app>.azurewebsites.net/api）に変更する。
  apiBase: "http://localhost:7071/api",

  // 管理画面の簡易アクセス制御（プロトタイプ用）。
  // 空文字なら制限なし。値を設定すると /admin?key=<値> のときだけ表示する。
  // ※ 静的サイトのクライアント側チェックのため、本格的な認証ではない。
  adminKey: "",

  rooms: {
    "room_1-1": { name: "一階男子トイレ_1" },
  },
};
