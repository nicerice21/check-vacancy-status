# Azure Functions（受信・照会 API）

ゲートウェイからのデータ受信と、WebUI 向けの照会 API を提供する。

詳細は `docs/詳細設計書.md` §4.2・§6 を参照。

## エンドポイント

| メソッド/パス        | 認証        | 説明                           |
| -------------------- | ----------- | ------------------------------ |
| `POST /api/ingest`   | `X-API-Key` | 受信・状態更新・履歴/テレメトリ記録 |
| `GET /api/state`     | なし        | 最新状態の取得                 |
| `GET /api/history`   | なし        | 状態変化履歴の取得             |
| `GET /api/telemetry` | なし        | テレメトリ時系列の取得         |
| `GET /api/export`    | なし        | テレメトリの CSV/JSON 出力     |

## モジュール構成

| ファイル            | 役割                                     |
| ------------------- | ---------------------------------------- |
| `function_app.py`   | ルーティング・入出力                     |
| `db.py`             | Cosmos DB クライアント（3 コンテナ）     |
| `service.py`        | 状態変化判定・検証など純粋ロジック       |
| `setup_cosmos.py`   | DB/コンテナ作成スクリプト                |
| `tests/`            | `service` の単体テスト（pytest）         |

## 環境変数

| キー                 | 内容                               |
| -------------------- | ---------------------------------- |
| `CosmosDBConnection` | Cosmos DB 接続文字列               |
| `GATEWAY_API_KEY`    | ingest 用 API キー                 |
| `DB_NAME`            | データベース名（例: `vacancy-db`） |

## セットアップ

```powershell
# 1. 依存関係の導入
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt -r requirements-dev.txt

# 2. ローカル設定
Copy-Item local.settings.json.example local.settings.json  # 値を設定する

# 3. Cosmos DB の DB とコンテナを作成（TTL も設定される）
python setup_cosmos.py "<connection-string>"

# 4. 起動
func start
```

`local.settings.json` は秘密情報を含むためコミットしない（`.gitignore` 済み）。

## テスト

```powershell
python -m pytest tests -q
```

Cosmos DB に依存しない `service.py` のロジック（状態変化判定・入力検証・CSV 整形）を
フェイクストアで検証する。
