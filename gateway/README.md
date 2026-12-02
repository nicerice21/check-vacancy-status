# ゲートウェイ（PC 常駐ソフト）

MONOSTICK のシリアル出力（アスキー形式）を受信・解析し、Azure Functions の
`POST /api/ingest` へ転送する .NET ワーカーサービス。

詳細は `docs/詳細設計書.md` §4.1・§5 を参照。

## 構成

| ファイル              | 役割                                             |
| --------------------- | ------------------------------------------------ |
| `Program.cs`          | Host 構築・DI・起動モード（トレイ / コンソール / サービス） |
| `TrayApplicationContext.cs` | タスクトレイ常駐 UI（状態・ログ・終了）    |
| `GatewayStatus.cs`    | トレイ表示用の稼働状況と通知                     |
| `ConsoleSupport.cs`   | `--console` 時に呼び出し元のコンソールへ接続     |
| `GatewayOptions.cs`   | 設定（シリアル / Azure / 部屋 / リトライ）       |
| `TweliteParser.cs`    | アスキー形式パケットの解析・チェックサム検証     |
| `SerialReceiver.cs`   | シリアル受信 → キュー                            |
| `IngestSender.cs`     | キュー → ingest 送信（リトライ・退避）           |
| `BufferStore.cs`      | 送信失敗時の `buffer.jsonl` 退避・再送           |
| `IngestClient.cs`     | ingest API への HTTP クライアント                |
| `FileLoggerProvider.cs` | ファイルログ（`gateway.log`）                  |
| `Assets/gateway.ico`  | トレイ / EXE 用アイコン                          |
| `scripts/install-startup.ps1` | ログオン時の自動起動を登録する             |
| `scripts/install-service.ps1` | Windows サービス登録スクリプト           |
| `scripts/capture-serial.ps1` | シリアル出力のキャプチャ（診断用）      |
| `scripts/generate-icon.ps1` | アイコン生成（`gateway.ico` の再生成用）   |
| `tests/Gateway.Tests` | `TweliteParser` / 稼働状況 / ファイルログの単体テスト |

## ビルド・テスト

```powershell
dotnet test ..\VacancyMonitor.sln
```

## 実行

既定では**タスクトレイに常駐**し、コンソール ウィンドウは表示しない。
トレイ アイコンを右クリックすると次のメニューが使える。

- 状態（MONOSTICK の接続有無・送信エラーの有無）、最終受信時刻、最終送信時刻
- ログを開く / ログのフォルダーを開く（ダブルクリックでもログを開く）
- 終了

MONOSTICK の接続・切断や ingest 送信の失敗はバルーン通知で知らせる。
二重起動は Mutex で防止している。設定・ログ・退避ファイルの相対パスは、
exe と同じフォルダーを基準にする（ログオン時の自動起動でも同じ場所に出力される）。

開発中にログをコンソールで見たい場合は `--console` を付ける。

```powershell
dotnet run --project gateway -- --console
```

`appsettings.json` の `Serial` を実機に合わせて設定する。`PortName` が空の場合は
**FTDI の MONOSTICK を自動検出**するため、Bluetooth などの関係のない COM ポートを
開くことはない（`AutoDetect: false` で無効化できる）。

```json
"Serial": { "PortName": "", "AutoDetect": true, "BaudRate": 115200 }
```

ポートを固定する場合は `PortName` に `COM9` などを設定する。設定は環境変数や
ユーザーシークレットでも上書きできる。

```powershell
# 環境変数で指定
$env:Serial__PortName = "COM9"
dotnet run

# ユーザーシークレットで指定
dotnet user-secrets set "Serial:PortName" "COM9"
dotnet run
```

秘密情報（`Azure.ApiKey`）もユーザーシークレットか環境変数で上書きする。

```powershell
dotnet user-secrets set "Azure:ApiKey" "<GATEWAY_API_KEY>"
dotnet run
```

環境変数でも指定できる（`__` がセクション区切り）。

```powershell
$env:Azure__IngestUrl = "https://<functions-host>/api/ingest"
$env:Azure__ApiKey = "<GATEWAY_API_KEY>"
dotnet run
```

## 実機での確認（MONOSTICK）

1. MONOSTICK に **App_Wings（親機アプリ）** を書き込む。別のアプリが入っていると
   受信パケットが `0x01`（任意データ）形式で出力され、`0x81` パーサでは解釈できない。
2. デバイスマネージャーで COM ポートを確認する（FTDI の「USB Serial Port」）。
3. シリアル出力をそのまま確認する。

```powershell
.\scripts\capture-serial.ps1 -PortName COM9 -Seconds 20
```

App_Wings が正しく動作していれば `:78811501...` のような `0x81` パケットが流れる。

実測例（COM9・子機 LID 未設定 `0x78`）:

```
:78811501AB820124C0000C17000BF31C8000410C2407CFDB   # 使用中・定期送信
:78811501AE820124C0000E33000BF41C0101420D2407D133   # 空室・変化通知
```

- 電源電圧: 3059〜3060 mV
- DI1 の変化（空室↔使用中）を確認済み
- 状態判定: リードスイッチ ON（DI1=Low、マグネット接近）→ `vacant`、OFF（DI1=High）→ `occupied`

## ログ

標準出力に加えて、実行ディレクトリ（exe と同じフォルダー）の `gateway.log` に追記する。
トレイ メニューの「ログを開く」からも開ける。出力先は `FileLogPath`
（環境変数 `FileLogPath`）で変更できる。

```powershell
$env:FileLogPath = "C:\Logs\gateway.log"
```

受信パケット・送信結果・エラー（シリアル切断、ingest 失敗など）を記録する。

## 自動起動

### タスクトレイ常駐（既定・推奨）

ログオン時に自動起動するショートカットをスタートアップに登録する（管理者権限は不要）。

```powershell
# 事前に「配布」の publish を実行しておく
.\scripts\install-startup.ps1

# 解除する場合
.\scripts\install-startup.ps1 -Uninstall
```

### Windows サービス

画面なしで常時稼働させたい場合は、管理者権限の PowerShell で
publish 済みの `Gateway.exe` をサービスとして登録する。サービスとして起動された
場合はタスクトレイ UI を出さず、ワーカーとして動作する（起動モードは自動判定）。

```powershell
.\scripts\install-service.ps1

# 削除する場合
.\scripts\install-service.ps1 -Uninstall
```

サービス名は `VacancyGateway`。`Program.cs` の `AddWindowsService` と対応している。

> タスクトレイ常駐とサービスを同時に動かすと COM ポートを奪い合うため、
> どちらか一方だけを使うこと。

### タスク スケジューラ

タスク スケジューラで「ログオン時に `Gateway.exe` を起動」するタスクを登録してもよい。

## 配布

### GitHub Releases（タグ push）

`v*` または `gateway-v*` 形式のタグを push すると、GitHub Actions
（`.github/workflows/release-gateway.yml`）がテスト・publish を実行し、
`Gateway-<version>-win-x64.zip`（`Gateway.exe` + `appsettings.json`）と
SHA-256 チェックサムを添付した Release を作成する。

```powershell
git tag v1.0.0
git push origin v1.0.0

# コンポーネント名を付けたタグでもよい
git tag gateway-v1.0.0
git push origin gateway-v1.0.0
```

タグは `main` のリリース対象コミットに付ける。バージョンは
`1.2.3` / `1.2.3-beta.1` のような SemVer とする。

### ローカルで publish

```powershell
dotnet publish -p:PublishProfile=win-x64
```

または従来どおりコマンドで指定する場合:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

出力は `bin/Release/net10.0-windows/win-x64/publish/Gateway.exe`。`appsettings.json` と
合わせて配置すれば .NET ランタイムなしで動作する。アイコンは exe に埋め込まれる。
