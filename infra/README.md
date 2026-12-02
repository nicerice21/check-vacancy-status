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

Cosmos DB はリージョン容量やサブスクリプションのアクセス制限で作成に失敗する
ことがある（`ServiceUnavailable: high demand in ...`）。その場合は `cosmosLocation`
だけを別の許可リージョン（例: `australiaeast`）に変更して再デプロイする。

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

ワークフローは以下も自動で行う。

- SWA のデプロイトークンを CLI で取得
- Functions の CORS に SWA のオリジンを追加
- `web/js/config.js` の `apiBase` を Functions の URL に置換
- Cosmos DB のリージョンは入力 `cosmosLocation`（既定 `australiaeast`）で指定

> 注: OIDC は「アプリ登録 + フェデレーション資格情報」と、リソースグループへの
> Contributor ロール付与で設定する。具体的な手順は次節を参照。

## OIDC 用サービスプリンシパルの設定（PowerShell）

GitHub Actions から Azure へは OIDC（シークレットレス）でログインする。
初回のみ、以下を PowerShell で実行して「アプリ登録 + サービスプリンシパル +
フェデレーション資格情報 + ロール割り当て」を作成する。

### 前提

- Azure CLI（`az`）と GitHub CLI（`gh`）にログイン済みであること
- アプリ登録を作成できる権限（Application Administrator など）と、
  ロールを割り当てできる権限（Owner / User Access Administrator）があること
- PowerShell 7 を推奨（`-Encoding utf8NoBOM` を使うため。5.1 の場合は §5 の注記を参照）

### 1. 変数

```powershell
$SubscriptionId = az account show --query id -o tsv
$TenantId       = az account show --query tenantId -o tsv
$ResourceGroup  = "rg-vacancy"
$Repo           = "nicerice21/check-vacancy-status"
$AppName        = "vacancy-github-oidc"
$Owner, $RepoName = $Repo -split "/"
```

### 2. リソースグループ

ワークフロー内の `az group create` が成功するよう、先に作成しておく。

```powershell
az group create --name $ResourceGroup --location eastasia
```

### 3. アプリ登録 + サービスプリンシパル

```powershell
$ClientId    = az ad app create --display-name $AppName --query appId -o tsv
$AppObjectId = az ad app show --id $ClientId --query id -o tsv
az ad sp create --id $ClientId --output none
```

`$ClientId` が `AZURE_CLIENT_ID` に設定する値。`$AppObjectId` はフェデレーション
資格情報の操作に使う **オブジェクト ID** で、Secret には不要（`appId` と混同しない）。

### 4. subject（イミュータブル形式）の組み立て

GitHub は 2026-07-15 以降に作成・改名・移転されたリポジトリに対して、owner / repo の
数値 ID を含むイミュータブルな subject を発行する。

```text
repo:<owner>@<owner_id>/<repo>@<repo_id>:ref:refs/heads/main
```

owner ID と repo ID は GitHub API から取得する。

```powershell
$OwnerId = gh api "users/$Owner" --jq '.id'
$RepoId  = gh api "repos/$Repo" --jq '.id'
$Subject = "repo:${Owner}@${OwnerId}/${RepoName}@${RepoId}:ref:refs/heads/main"
```

> PowerShell の文字列内では `$RepoId:ref` の `:` が変数名の区切りと解釈され、
> `$RepoId` と `ref:refs` が消える。必ず `${RepoId}` のように波括弧で囲む。

> 実際に発行される subject は、Actions の `azure/login` ログの
> `subject claim - ...` で確認できる。ここの値と一致しないと
> `AADSTS700213: No matching federated identity record found` になる。

### 5. フェデレーション資格情報の作成

```powershell
$Credential = [ordered]@{
  name      = "github-main"
  issuer    = "https://token.actions.githubusercontent.com"
  subject   = $Subject
  audiences = @("api://AzureADTokenExchange")
} | ConvertTo-Json -Depth 5

$CredentialPath = Join-Path $env:TEMP "github-main-fic.json"
Set-Content -Path $CredentialPath -Value $Credential -Encoding utf8NoBOM

az ad app federated-credential create `
  --id $AppObjectId `
  --parameters "@$CredentialPath"
```

> PowerShell 5.1 には `utf8NoBOM` がないため、BOM 無しで書き出す。
>
> ```powershell
> [System.IO.File]::WriteAllText(
>   $CredentialPath, $Credential, (New-Object System.Text.UTF8Encoding($false)))
> ```

GitHub Environments を使う場合の subject は
`repo:<owner>@<owner_id>/<repo>@<repo_id>:environment:<name>` になる。

### 6. ロール割り当て

```powershell
az role assignment create `
  --assignee $ClientId `
  --role Contributor `
  --scope "/subscriptions/$SubscriptionId/resourceGroups/$ResourceGroup"
```

リソースグループの作成もワークフローに任せる場合は、サブスクリプションスコープに
Contributor を付与する（権限は広くなる）。

### 7. GitHub Secrets の登録

```powershell
gh secret set AZURE_CLIENT_ID --body $ClientId
gh secret set AZURE_TENANT_ID --body $TenantId
gh secret set AZURE_SUBSCRIPTION_ID --body $SubscriptionId
gh secret set AZURE_RESOURCE_GROUP --body $ResourceGroup
```

### 8. 確認

```powershell
az ad app federated-credential list --id $AppObjectId -o table
az role assignment list --assignee $ClientId --all -o table

# 登録された subject が組み立てた値と一致するか確認する
$Registered = az ad app federated-credential list `
  --id $AppObjectId --query "[?name=='github-main'].subject" -o tsv
if ($Registered -ne $Subject) { Write-Error "subject 不一致: $Registered" }
```

Actions → **Deploy** を実行し、`azure/login` が成功することを確認する。
OIDC はシークレットレスなため、ローカルから `az login --service-principal` での
事前確認はできない。

### 既存の資格情報をイミュータブル subject に更新する場合

旧形式（`repo:<owner>/<repo>:ref:refs/heads/main`）で作成済みの場合は、
subject を更新する。以下は §1・§4 の変数（`$AppName`, `$Subject` など）を
設定済みの前提。`--federated-credential-id` には資格情報の名前を指定する。

```powershell
$ClientId    = az ad app list --display-name $AppName --query "[0].appId" -o tsv
$AppObjectId = az ad app show --id $ClientId --query id -o tsv

$UpdatedCredential = [ordered]@{
  name      = "github-main"
  issuer    = "https://token.actions.githubusercontent.com"
  subject   = $Subject
  audiences = @("api://AzureADTokenExchange")
} | ConvertTo-Json -Depth 5

$UpdatedCredentialPath = Join-Path $env:TEMP "github-main-fic.json"
Set-Content -Path $UpdatedCredentialPath -Value $UpdatedCredential -Encoding utf8NoBOM

az ad app federated-credential update `
  --id $AppObjectId `
  --federated-credential-id "github-main" `
  --parameters "@$UpdatedCredentialPath"
```

ダウンタイムを避ける場合は、別名で新規作成 → ワークフローで動作確認 →
旧資格情報を削除の順で行う（同じ名前では作成できないため別名にする）。

```powershell
$NewCredential = [ordered]@{
  name      = "github-main-immutable"
  issuer    = "https://token.actions.githubusercontent.com"
  subject   = $Subject
  audiences = @("api://AzureADTokenExchange")
} | ConvertTo-Json -Depth 5

$NewCredentialPath = Join-Path $env:TEMP "github-main-immutable-fic.json"
Set-Content -Path $NewCredentialPath -Value $NewCredential -Encoding utf8NoBOM

az ad app federated-credential create `
  --id $AppObjectId `
  --parameters "@$NewCredentialPath"

# ワークフローが成功したら旧資格情報を削除
az ad app federated-credential delete `
  --id $AppObjectId `
  --federated-credential-id "github-main"
```

### トラブルシューティング

| 症状 | 原因と対処 |
| --- | --- |
| `AADSTS700213: No matching federated identity record found` | `subject` の不一致。ログの `subject claim` をそのまま使う。数値 ID の有無を確認 |
| subject が `...check-vacancy-status@/heads/main` のように欠ける | PowerShell の文字列補間で `$RepoId:ref` の `:` が変数名として解釈されている。`${RepoId}` を使う |
| `AADSTS70021`（一致するフェデレーション ID がない） | `issuer` / `audiences` の誤り。`https://token.actions.githubusercontent.com` と `api://AzureADTokenExchange` は固定 |
| `az group create` が 403 | ロールがリソースグループスコープのみ。RG を事前作成するか、サブスクリプションスコープに変更 |
| フェデレーション資格情報の操作が失敗 | `--id` に `appId`（クライアント ID）を渡している。`az ad app show --query id` のオブジェクト ID を使う |
| リポジトリ改名・移転後にログインできない | イミュータブル subject なら ID は変わらない。旧形式のままなら subject を更新する |
