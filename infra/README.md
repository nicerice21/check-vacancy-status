# インフラ定義（Bicep）

空室状態監視システムの Azure リソースを定義する（詳細設計書 §11）。

| リソース | 内容 |
| --- | --- |
| Cosmos DB | サーバーレス + DB `vacancy-db` + 3 コンテナ（`state_history`/`telemetry` は TTL 30 日） |
| Storage アカウント | Azure Functions の実行基盤 |
| Azure Functions | 消費プラン / Linux / Python 3.12、アプリ設定（Cosmos 接続文字列・API キー等）を注入 |
| Static Web Apps | WebUI のホスティング（Free） |

## リージョンについて

このリポジトリは **Azure for Students** サブスクリプションを想定しており、
サブスクリプションのポリシー（`sys.regionrestriction`）でデプロイ可能な
リージョンが以下に限定される。

```
malaysiawest / australiaeast / indiasouthcentral / eastasia / indonesiacentral
```

そのため既定値は `eastasia` としている。また Static Web Apps（Free）は利用可能
リージョンがさらに限定されるため、`staticWebAppLocation` を別パラメータにしている
（既定 `eastasia`）。

## デプロイ（CLI）

```powershell
# 1. リソースグループ作成
az group create --name rg-vacancy --location eastasia

# 2. API キーを生成（例: 32 文字のランダム文字列）
$gatewayApiKey = -join ((48..57)+(97..122) | Get-Random -Count 32 | ForEach-Object {[char]$_})

# 3. デプロイ
az deployment group create `
  --resource-group rg-vacancy `
  --template-file infra/main.bicep `
  --parameters gatewayApiKey=$gatewayApiKey
```

## 出力

| 出力 | 内容 |
| --- | --- |
| `functionsUrl` | Functions のベース URL（`web/js/config.js` の `apiBase` に設定する） |
| `staticWebAppName` | Static Web Apps の名前（URL は `https://<name>.azurestaticapps.net`） |
| `cosmosEndpoint` | Cosmos DB エンドポイント |

## アプリのデプロイ

GitHub Actions（`.github/workflows/deploy.yml`）でインフラとアプリを一括デプロイ
できる。必要なシークレットは下記のとおり。

| シークレット | 内容 |
| --- | --- |
| `AZURE_CLIENT_ID` / `AZURE_TENANT_ID` / `AZURE_SUBSCRIPTION_ID` | OIDC 用のサービスプリンシパル情報 |
| `AZURE_RESOURCE_GROUP` | デプロイ先リソースグループ名（例: `rg-vacancy`） |
| `AZURE_STATIC_WEB_APPS_API_TOKEN` | Static Web Apps のデプロイトークン（`az staticwebapp secrets list --name <swa> --query properties.apiKey` で取得） |

> 注: ワークフローは未実行のため、初回デプロイ時は手順・シークレットを実環境に
> 合わせて調整すること。
