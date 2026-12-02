# Azure Functions（受信・照会 API）

ゲートウェイからのデータ受信と、WebUI 向けの照会 API を提供する。

> **現状: スケルトン。** ルーティング・入力検証・API キー検証のみ実装済みで、
> Cosmos DB への読み書きは未実装（各エンドポイントは `501 Not Implemented` を返す）。

詳細は `docs/詳細設計書.md` §4.2・§6 を参照。

## エンドポイント

| メソッド/パス        | 認証        | 状態     |
| -------------------- | ----------- | -------- |
| `POST /api/ingest`   | `X-API-Key` | 未実装   |
| `GET /api/state`     | なし        | 未実装   |
| `GET /api/history`   | なし        | 未実装   |
| `GET /api/telemetry` | なし        | 未実装   |
| `GET /api/export`    | なし        | 未実装   |

## ローカル実行

```powershell
cd functions
Copy-Item local.settings.json.example local.settings.json  # 値を設定する
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
func start
```

`local.settings.json` は秘密情報を含むためコミットしない（`.gitignore` 済み）。

## 環境変数

| キー                 | 内容                               |
| -------------------- | ---------------------------------- |
| `CosmosDBConnection` | Cosmos DB 接続文字列               |
| `GATEWAY_API_KEY`    | ingest 用 API キー                 |
| `DB_NAME`            | データベース名（例: `vacancy-db`） |
