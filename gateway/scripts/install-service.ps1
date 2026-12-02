param(
    [string]$ExePath = (Join-Path $PSScriptRoot "..\bin\Release\net10.0-windows\win-x64\publish\Gateway.exe"),
    [switch]$Uninstall
)

# Windows サービスとして登録・削除する（管理者権限で実行する）。
# 詳細設計書 §5.6 の自動起動に対応する。

$ErrorActionPreference = "Stop"
$serviceName = "VacancyGateway"

if ($Uninstall) {
    sc.exe stop $serviceName | Out-Null
    sc.exe delete $serviceName | Out-Null
    Write-Host "サービス '$serviceName' を削除しました。"
    return
}

$resolved = (Resolve-Path $ExePath).Path

sc.exe create $serviceName binPath= "`"$resolved`"" start= auto | Out-Null
sc.exe description $serviceName "空室状態監視システム ゲートウェイ" | Out-Null
sc.exe start $serviceName | Out-Null

Write-Host "サービス '$serviceName' を登録・開始しました: $resolved"
