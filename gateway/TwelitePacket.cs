namespace Gateway;

/// <summary>
/// App_TweLite の状態通知（0x81）から取り出した値。
/// </summary>
/// <param name="Lid">送信元の論理デバイス ID。</param>
/// <param name="Lqi">リンク品質。</param>
/// <param name="BatteryMv">電源電圧 [mV]。</param>
/// <param name="IsReedSwitchOn">DI1 が Low（リードスイッチ ON＝マグネット接近）なら true。</param>
/// <param name="IsRegular">定期送信（ハートビート）なら true。</param>
/// <param name="ReceivedAt">ゲートウェイの受信時刻。</param>
public sealed record TwelitePacket(
    byte Lid,
    byte Lqi,
    int BatteryMv,
    bool IsReedSwitchOn,
    bool IsRegular,
    DateTimeOffset ReceivedAt)
{
    /// <summary>
    /// ingest API へ送る状態文字列。
    /// リードスイッチ ON（マグネット接近）＝鍵が鍵掛け部にある＝空室として扱う。
    /// </summary>
    public string State => IsReedSwitchOn ? "vacant" : "occupied";
}
