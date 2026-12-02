# WebUI（Static Web Apps）

素の HTML / CSS / JavaScript で構成した状態表示画面と管理ダッシュボード。
Azure Functions の照会 API を 5 秒間隔でポーリングする。

> **現状: スケルトン。** 画面の骨組みとポーリング処理のみ。API が未実装のため、
> 現時点では「状態不明」が表示される。

詳細は `docs/WebUI仕様書.md` と `docs/詳細設計書.md` §7 を参照。

## ファイル構成

| ファイル                 | 役割                                       |
| ------------------------ | ------------------------------------------ |
| `index.html`             | 状態表示画面（一般利用者向け、`/`）        |
| `admin.html`             | 管理ダッシュボード（`/admin`）             |
| `css/style.css`          | 共通スタイル・状態色の定義                 |
| `js/config.js`           | API ベース URL・room_id → 表示名           |
| `js/state.js`            | 状態表示のポーリング                       |
| `js/admin.js`            | 管理ダッシュボード（Chart.js 含む）        |
| `staticwebapp.config.json` | `/admin` → `admin.html` のルーティング    |

## ローカル確認

`config.js` の `apiBase` をローカルの Functions（既定 `http://localhost:7071/api`）
に向けたうえで、任意の静的サーバで `web/` を配信する。

```powershell
npx http-server web -p 8080
```

- 状態表示: `http://localhost:8080/`
- 管理画面: `http://localhost:8080/admin.html`

## 設定

`js/config.js` の `rooms` に `room_id` と表示名を定義する。複数部屋へ拡張する
場合はここに追加する（フェーズ2）。
