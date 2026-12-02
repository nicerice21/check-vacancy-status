# check-vacancy-status

スライドラッチ錠の鍵の有無をリードスイッチで検知し、TWELITE → MONOSTICK →
Azure 経由で部屋の空室/使用中を Web に表示するシステム。

## ドキュメント

| ファイル                  | 内容                                                       |
| ------------------------- | ---------------------------------------------------------- |
| `docs/要件定義書.md`      | 要件（FR / NFR / HW）・受け入れ基準                         |
| `docs/WebUI仕様書.md`     | 画面・配色・表示項目・ポーリング仕様                       |
| `docs/詳細設計書.md`      | パケット形式・Cosmos DB スキーマ・API・各コンポーネント設計 |

## リポジトリ構成

```
gateway/     PC 常駐ソフト（.NET 10 / C#）
functions/   Azure Functions（Python、受信・照会 API）
web/         Static Web Apps（素の HTML/CSS/JS）
docs/        設計ドキュメント（日本語）
```

> **現状: スキャフォールド段階。** ディレクトリ構成・ビルド基盤・画面の骨組み・
> パケットパーサーのみ実装済み。Cosmos DB アクセスや状態遷移判定などの機能は
> 今後実装する（`functions/` の各 API は `501 Not Implemented` を返す）。

## 開発環境

| 対象      | 必要なもの                                     |
| --------- | ---------------------------------------------- |
| gateway   | .NET 10 SDK                                    |
| functions | Python 3.12 / Azure Functions Core Tools       |
| web       | 任意の静的ファイルサーバ（Node.js 等）         |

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

## CI

GitHub Actions（`.github/workflows/ci.yml`）でゲートウェイのテストと
Functions の構文チェックを実行する。
