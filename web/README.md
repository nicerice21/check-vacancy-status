# WebUI（Static Web Apps）

素の HTML / CSS / JavaScript で構成した状態表示画面と管理ダッシュボード。
Azure Functions の照会 API を 5 秒間隔でポーリングする。

詳細は `docs/WebUI仕様書.md` と `docs/詳細設計書.md` §7 を参照。

## 機能

### 状態表示画面（`/`）
- 空室 / 使用中 / 状態不明を色＋文字で表示
- 5 秒ポーリング、最終更新日時
- 更新が 10 分以上古い場合は「（更新が古い可能性）」を付記
- 取得失敗時は「状態不明」＋「取得できません」

### 管理ダッシュボード（`/admin`）
- 現在状態・電池残量（正常 / 注意 / 交換推奨）
- Chart.js による電圧の時系列グラフ（期間: 24時間 / 7日 / 30日）
- 交換目安の簡易推計（最小二乗法による低下傾向から算出、1 時間以上のデータが必要）
- 状態変化履歴（降順・「もっと見る」で追加取得）
- 死活監視（最終受信から 15 分で「途絶」）
- 選択期間のテレメトリを CSV / JSON でエクスポート

## ファイル構成

| ファイル                 | 役割                                       |
| ------------------------ | ------------------------------------------ |
| `index.html`             | 状態表示画面（一般利用者向け、`/`）        |
| `admin.html`             | 管理ダッシュボード（`/admin`）             |
| `css/style.css`          | 共通スタイル・状態色の定義                 |
| `js/config.js`           | API ベース URL・簡易キー・room_id → 表示名 |
| `js/state.js`            | 状態表示のポーリング                       |
| `js/admin.js`            | 管理ダッシュボード（Chart.js 含む）        |
| `staticwebapp.config.json` | `/admin` → `admin.html` のルーティング    |

## 設定（`js/config.js`）

| キー | 内容 |
| --- | --- |
| `apiBase` | Azure Functions のベース URL。ローカルは `http://localhost:7071/api`、デプロイ後は `https://<app>.azurewebsites.net/api` |
| `adminKey` | 設定すると `/admin?key=<値>` のときだけ管理画面を表示（プロトタイプ用の簡易チェック） |
| `rooms` | `room_id` → 表示名。複数部屋化する場合はここに追加 |

> `adminKey` は静的サイト上のクライアント側チェックであり、本格的な認証では
> ない。本運用時は Azure AD B2C 等の導入を検討する（要件定義書でスコープ外）。

## ローカル確認

`config.js` の `apiBase` をローカルの Functions（既定 `http://localhost:7071/api`）
に向けたうえで、任意の静的サーバで `web/` を配信する。

```powershell
npx http-server web -p 8080
```

- 状態表示: `http://localhost:8080/`
- 管理画面: `http://localhost:8080/admin.html`（`adminKey` 設定時は `?key=...` を付加）

## デプロイ後

`js/config.js` の `apiBase` を Functions の URL に変更してから Static Web Apps に
デプロイする（`infra/README.md` の出力 `functionsUrl` を参照）。
