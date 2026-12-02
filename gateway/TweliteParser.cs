namespace Gateway;

/// <summary>
/// MONOSTICK が出力するアスキー形式（16 進文字列）のパーサ。
/// 詳細設計書 §4.1 のパケット形式に対応する。
/// </summary>
public sealed class TweliteParser
{
    /// <summary>App_TweLite の状態通知コマンド。</summary>
    public const byte StateNotificationCommand = 0x81;

    /// <summary>ペイロード 23 バイト + チェックサム 1 バイト。</summary>
    public const int PacketLength = 24;

    private const int PayloadLength = 23;

    /// <summary>
    /// 1 行のシリアル出力を解析する。形式不正・チェックサム不一致・対象外コマンドは false を返す。
    /// </summary>
    public bool TryParse(string? line, out TwelitePacket packet)
    {
        packet = default!;

        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var trimmed = line.Trim();
        if (trimmed.Length < 2 || trimmed[0] != ':')
        {
            return false;
        }

        byte[] raw;
        try
        {
            raw = Convert.FromHexString(trimmed.AsSpan(1));
        }
        catch (FormatException)
        {
            return false;
        }

        if (raw.Length != PacketLength)
        {
            return false;
        }

        // チェックサム: ペイロード全バイトの合計の 2 の補数（下位 8 ビット）。
        var sum = 0;
        for (var i = 0; i < PayloadLength; i++)
        {
            sum += raw[i];
        }

        var expected = (byte)((0x100 - (sum & 0xFF)) & 0xFF);
        if (raw[PayloadLength] != expected)
        {
            return false;
        }

        if (raw[1] != StateNotificationCommand)
        {
            return false;
        }

        var diByte = raw[16];

        packet = new TwelitePacket(
            Lid: raw[0],
            Lqi: raw[4],
            BatteryMv: (raw[13] << 8) | raw[14],
            IsReedSwitchOn: (diByte & 0x01) != 0,
            IsRegular: (diByte & 0x80) != 0,
            ReceivedAt: DateTimeOffset.UtcNow);

        return true;
    }
}
