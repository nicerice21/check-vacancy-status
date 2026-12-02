# check-vacancy-status

スライドラッチ錠の鍵の有無をリードスイッチで検知し、TWELITE → MONOSTICK →
Azure 経由で部屋の空室/使用中を Web に表示するシステム。

## ドキュメント

| ファイル              | 内容                                                        |
| --------------------- | ----------------------------------------------------------- |
| `docs/要件定義書.md`  | 要件（FR / NFR / HW）・受け入れ基準                         |
| `docs/WebUI仕様書.md` | 画面・配色・表示項目・ポーリング仕様                        |
| `docs/詳細設計書.md`  | パケット形式・Cosmos DB スキーマ・API・各コンポーネント設計 |

## リポジトリ構成

```
gateway/     PC 常駐ソフト（.NET 10 / C#）
functions/   Azure Functions（Python、受信・照会 API）
web/         Static Web Apps（素の HTML/CSS/JS）
infra/       Azure インフラ定義（Bicep）
docs/        設計ドキュメント（日本語）
```

> **現状: 機能実装フェーズ。** gateway のパケット受信・ingest 送信、Functions の
> 5 API（Cosmos DB 永続化）、WebUI（状態表示・管理ダッシュボード・グラフ・
> エクスポート）まで実装済み。API の接続先は `web/js/config.js` で設定する。

## 開発環境

| 対象      | 必要なもの                               |
| --------- | ---------------------------------------- |
| gateway   | .NET 10 SDK                              |
| functions | Python 3.12 / Azure Functions Core Tools |
| web       | 任意の静的ファイルサーバ（Node.js 等）   |

## クイックスタート

```powershell
# ゲートウェイのビルド・テスト
dotnet test VacancyMonitor.sln

# Functions のローカル起動
cd functions
Copy-Item local.settings.json.example local.settings.json
pip install -r requirements.txt
func start

# WebUI の表示（別ターミナル）
npx http-server web -p 8080
```

各コンポーネントの詳細は `gateway/README.md`、`functions/README.md`、
`web/README.md` を参照。

## CI / デプロイ

- CI（`.github/workflows/ci.yml`）: ゲートウェイのテストと Functions の構文・import・テストを実行。
- デプロイ（`.github/workflows/deploy.yml`）: Bicep でインフラ（Functions / Cosmos DB / SWA）を構築し、アプリをデプロイ（手動実行）。詳細は `infra/README.md` を参照。
- リリース（`.github/workflows/release-gateway.yml`）: `v*` / `gateway-v*` タグの push でゲートウェイの単一 EXE をビルドし、GitHub Release に添付する。

## 子機

子機にはTWELITE DIPモジュールとリードスイッチを使用します．

### 回路図

<div align="center"><img src="./docs/images/circuit-diagram.png" width="400"></div>

### 概観

<div align="center"><img src="./docs/images/overview.jpg" width="400"></div>