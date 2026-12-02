namespace Gateway.Tests;

public sealed class TweliteParserTests
{
    /// <summary>詳細設計書 §4.1.1 のサンプルパケット（リードスイッチ ON・定期送信）。</summary>
    private const string SampleLine = ":78811501C98201015A000391000C2E00810301FFFFFFFFFB";

    private readonly TweliteParser _parser = new();

    [Fact]
    public void Parses_sample_packet()
    {
        Assert.True(_parser.TryParse(SampleLine, out var packet));
        Assert.Equal(0x78, packet.Lid);
        Assert.Equal(0xC9, packet.Lqi);
        Assert.Equal(3118, packet.BatteryMv);
        Assert.True(packet.IsReedSwitchOn);
        Assert.True(packet.IsRegular);
        Assert.Equal("vacant", packet.State);
    }

    [Theory]
    [InlineData(0x00, "occupied", false)] // DI1=High（リードスイッチ OFF）
    [InlineData(0x01, "vacant", false)] // DI1=Low（リードスイッチ ON）
    [InlineData(0x80, "occupied", true)] // 定期送信
    [InlineData(0x81, "vacant", true)] // 定期送信
    public void Maps_reed_switch_on_to_vacant(byte diByte, string expectedState, bool expectedRegular)
    {
        var line = BuildLine(SampleLine, diByte);

        Assert.True(_parser.TryParse(line, out var packet));
        Assert.Equal(expectedState, packet.State);
        Assert.Equal(expectedRegular, packet.IsRegular);
    }

    [Fact]
    public void Rejects_bad_checksum()
    {
        var line = SampleLine[..^2] + "00";

        Assert.False(_parser.TryParse(line, out _));
    }

    /// <summary>実機（MONOSTICK + App_Wings + App_TweLite 子機）で捕捉したパケット。</summary>
    [Theory]
    [InlineData(":78811501AB820124C0000C17000BF31C8000410C2407CFDB", 3059, false, true)] // 使用中・定期送信
    [InlineData(":78811501AE820124C0000E33000BF41C0101420D2407D133", 3060, true, false)] // 空室・変化通知
    public void Parses_packets_captured_from_real_device(
        string line,
        int expectedBatteryMv,
        bool expectedReedSwitchOn,
        bool expectedRegular)
    {
        Assert.True(_parser.TryParse(line, out var packet));
        Assert.Equal(0x78, packet.Lid);
        Assert.Equal(expectedBatteryMv, packet.BatteryMv);
        Assert.Equal(expectedReedSwitchOn, packet.IsReedSwitchOn);
        Assert.Equal(expectedRegular, packet.IsRegular);
        Assert.Equal(expectedReedSwitchOn ? "vacant" : "occupied", packet.State);
    }

    [Fact]
    public void Rejects_non_state_notification_command()
    {
        var payload = Convert.FromHexString(SampleLine[1..]);
        payload[1] = 0x82;
        var line = Rebuild(payload);

        Assert.False(_parser.TryParse(line, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("78811501C98201015A000391000C2E00810301FFFFFFFFFB")] // ':' なし
    [InlineData(":7881")] // 長さ不足
    [InlineData(":ZZ811501C98201015A000391000C2E00810301FFFFFFFFFB")] // 16 進でない
    public void Rejects_invalid_lines(string line)
    {
        Assert.False(_parser.TryParse(line, out _));
    }

    /// <summary>サンプルの DI バイトを差し替え、チェックサムを再計算した行を返す。</summary>
    private static string BuildLine(string sampleLine, byte diByte)
    {
        var payload = Convert.FromHexString(sampleLine[1..]);
        payload[16] = diByte;
        return Rebuild(payload);
    }

    private static string Rebuild(byte[] packet)
    {
        var sum = 0;
        for (var i = 0; i < packet.Length - 1; i++)
        {
            sum += packet[i];
        }

        packet[^1] = (byte)((0x100 - (sum & 0xFF)) & 0xFF);
        return ":" + Convert.ToHexString(packet);
    }
}
