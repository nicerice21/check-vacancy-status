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
| `scripts/smoke_cosmos.py` | Cosmos DB との疎通・一連の動作確認 |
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

## ローカルで Cosmos DB エミュレーターを使う

Docker でエミュレーターを起動し、実際の Cosmos DB に対して疎通・一連の動作を
確認できる。パーティション数が少ないとコンテナ作成時に 503（high demand）が
出るため、`AZURE_COSMOS_EMULATOR_PARTITION_COUNT=10` を指定する。

```powershell
docker run -d --name cosmos-emulator `
  -p 8081:8081 -p 10251:10251 -p 10252:10252 -p 10253:10253 -p 10254:10254 `
  -m 4g --cpus=4 `
  -e AZURE_COSMOS_EMULATOR_PARTITION_COUNT=10 `
  -e AZURE_COSMOS_EMULATOR_ENABLE_DATA_PERSISTENCE=false `
  -e AZURE_COSMOS_EMULATOR_IP_ADDRESS_OVERRIDE=127.0.0.1 `
  mcr.microsoft.com/cosmosdb/linux/azure-cosmos-emulator:latest
```

エミュレーターの接続文字列（既知のマスターキー）:

```
AccountEndpoint=https://localhost:8081/;AccountKey=C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==;
```

起動完了後（ログに `Started N/N partitions` が出るまで待つ）に実行する。

```powershell
# DB とコンテナを作成（TTL 設定込み）
python setup_cosmos.py "<connection-string>"

# 疎通・一連の動作を確認
python scripts/smoke_cosmos.py "<connection-string>"
```
