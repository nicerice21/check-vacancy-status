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
| `COSMOS_CONNECTION_VERIFY` | 接続先の証明書を検証するか（既定 `true`）。ローカルの Cosmos DB エミュレーター（自己署名証明書）では `false` にする |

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

## フルスタックのローカル結合（実機 → Functions → Cosmos → WebUI）

実機の MONOSTICK から WebUI までを通しで確認する手順。

```powershell
# 1. Cosmos DB エミュレーター（前述の docker run）と Azurite を起動
docker start cosmos-emulator
npx azurite --silent --location "$env:TEMP\azurite"

# 2. DB / コンテナ作成（エミュレーターの自己署名証明書を許容）
$env:COSMOS_CONNECTION_VERIFY = "false"
python setup_cosmos.py "<emulator-connection-string>"

# 3. local.settings.json を用意
#    - CosmosDBConnection: エミュレーターの接続文字列
#    - GATEWAY_API_KEY: 任意のキー
#    - COSMOS_CONNECTION_VERIFY: "false"
#    - Host.CORS: "*"（ローカルで WebUI から呼ぶため）

# 4. Functions を起動
func start --port 7071

# 5. ゲートウェイ（実機 COM ポートを指定）
$env:Serial__PortName = "COM9"
$env:Azure__IngestUrl = "http://localhost:7071/api/ingest"
$env:Azure__ApiKey = "<GATEWAY_API_KEY>"
$env:Room__RoomId = "room-A"
dotnet run --project ..\gateway

# 6. WebUI
npx http-server ..\web -p 8080
```

`Host.CORS: "*"` はローカル確認用。本番（Static Web Apps）では接続元を限定する。

### 確認済み（2026-12-02）

- 実機（COM9）→ ゲートウェイ → Functions → Cosmos DB → WebUI まで疎通
- 鍵の抜き差しで `state_history` に vacant / occupied が記録され、WebUI に反映
- 電池残量グラフ・履歴・死活監視・CSV/JSON エクスポートが実データで表示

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
