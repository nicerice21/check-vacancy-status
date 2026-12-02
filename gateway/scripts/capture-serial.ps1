param(
    [string]$PortName = "COM3",
    [int]$BaudRate = 115200,
    [int]$Seconds = 20
)

# MONOSTICK のシリアル出力をそのまま表示する診断用スクリプト。
# App_Wings が入っていれば `:7881...`（App_TweLite の 0x81）が流れる。
# 使い方: .\scripts\capture-serial.ps1 -PortName COM9 -Seconds 20

$ErrorActionPreference = "Stop"

$port = New-Object System.IO.Ports.SerialPort $PortName, $BaudRate, None, 8, One
$port.ReadTimeout = 1000
$port.NewLine = "`r`n"

$port.Open()
Write-Host "capturing $PortName ($BaudRate 8N1) for $Seconds s..."

try {
    $end = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $end) {
        try {
            Write-Output $port.ReadLine()
        }
        catch [System.TimeoutException] {
        }
    }
}
finally {
    $port.Close()
}
