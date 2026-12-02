namespace Gateway;

/// <summary>
/// ゲートウェイ全体の設定。詳細設計書 §5.5 の appsettings.json に対応する。
/// </summary>
public sealed class GatewayOptions
{
    public SerialOptions Serial { get; set; } = new();

    public AzureOptions Azure { get; set; } = new();

    public RoomOptions Room { get; set; } = new();

    public RetryOptions Retry { get; set; } = new();

    /// <summary>送信失敗時の退避ファイル（JSON Lines）。</summary>
    public string BufferFile { get; set; } = "buffer.jsonl";
}

public sealed class SerialOptions
{
    /// <summary>空の場合は AutoDetect により MONOSTICK を探す。</summary>
    public string PortName { get; set; } = string.Empty;

    /// <summary>PortName が空のとき、FTDI（MONOSTICK）のポートを自動検出する。</summary>
    public bool AutoDetect { get; set; } = true;

    public int BaudRate { get; set; } = 115200;
}

public sealed class AzureOptions
{
    public string IngestUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;
}

public sealed class RoomOptions
{
    public string RoomId { get; set; } = "room-A";
}

public sealed class RetryOptions
{
    public int MaxAttempts { get; set; } = 3;

    /// <summary>各リトライ前の待機秒数。インデックスが試行回数に対応する。</summary>
    public int[] BackoffSeconds { get; set; } = [1, 5, 30];
}
