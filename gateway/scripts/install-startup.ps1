param(
    [string]$ExePath = (Join-Path $PSScriptRoot "..\bin\Release\net10.0-windows\win-x64\publish\Gateway.exe"),
    [switch]$Uninstall
)

# タスクトレイ常駐アプリをログオン時に自動起動する（管理者権限は不要）。
# 詳細設計書 §5.6 の自動起動に対応する。

$ErrorActionPreference = "Stop"
$startupFolder = [Environment]::GetFolderPath("Startup")
$shortcutPath = Join-Path $startupFolder "VacancyGateway.lnk"

if ($Uninstall) {
    if (Test-Path $shortcutPath) {
        Remove-Item $shortcutPath
        Write-Host "自動起動を解除しました: $shortcutPath"
    }
    else {
        Write-Host "自動起動は登録されていません: $shortcutPath"
    }
    return
}

$resolved = (Resolve-Path $ExePath).Path
$workingDirectory = Split-Path $resolved

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $resolved
$shortcut.WorkingDirectory = $workingDirectory
$shortcut.Description = "空室状態監視ゲートウェイ"
$shortcut.IconLocation = "$resolved,0"
$shortcut.Save()

Write-Host "ログオン時の自動起動を登録しました: $shortcutPath"
Write-Host "（Windows サービスとして動かす場合は scripts/install-service.ps1 を使う）"
