namespace Gateway.Tests;

public sealed class GatewayStatusTests
{
    [Fact]
    public void Notifies_connection_once_per_state_change()
    {
        var status = new GatewayStatus();

        status.MarkSerialConnected("COM9");
        status.MarkSerialConnected("COM9");

        Assert.True(status.TryDequeueNotification(out var connected));
        Assert.Equal("MONOSTICK に接続しました（COM9）。", connected.Message);
        Assert.False(connected.IsError);
        Assert.False(status.TryDequeueNotification(out _));
    }

    [Fact]
    public void Notifies_disconnection_only_when_state_or_reason_changes()
    {
        var status = new GatewayStatus();
        status.MarkSerialConnected("COM9");

        status.MarkSerialDisconnected("ポートが閉じられました。");
        Assert.True(status.TryDequeueNotification(out _)); // 接続通知
        Assert.True(status.TryDequeueNotification(out var disconnected));
        Assert.True(disconnected.IsError);

        // 同じ理由で再試行している間は通知しない。
        status.MarkSerialDisconnected("ポートが閉じられました。");
        Assert.False(status.TryDequeueNotification(out _));

        // 理由が変われば通知する。
        status.MarkSerialDisconnected("アクセスが拒否されました。");
        Assert.True(status.TryDequeueNotification(out _));
    }

    [Fact]
    public void Snapshot_reflects_latest_state()
    {
        var receivedAt = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(9));
        var sentAt = receivedAt.AddSeconds(1);
        var status = new GatewayStatus();

        status.MarkSerialConnected("COM9");
        status.MarkPacketReceived(receivedAt);
        status.MarkSent(sentAt);

        var snapshot = status.GetSnapshot();

        Assert.True(snapshot.IsSerialConnected);
        Assert.False(snapshot.IsSendFailing);
        Assert.Equal("COM9", snapshot.SerialPort);
        Assert.Equal(receivedAt, snapshot.LastPacketAt);
        Assert.Equal(sentAt, snapshot.LastSentAt);
    }

    [Fact]
    public void Send_failure_notifies_once_until_recovery()
    {
        var status = new GatewayStatus();

        status.MarkSendFailed("送信に失敗しました。");
        status.MarkSendFailed("送信に失敗しました。");

        Assert.True(status.TryDequeueNotification(out var failure));
        Assert.Equal("送信に失敗しました。", failure.Message);
        Assert.True(failure.IsError);
        Assert.True(status.GetSnapshot().IsSendFailing);
        Assert.False(status.TryDequeueNotification(out _));

        // 成功すると失敗状態が解け、次の失敗で再度通知する。
        status.MarkSent(DateTimeOffset.Now);
        Assert.False(status.GetSnapshot().IsSendFailing);
        status.MarkSendFailed("送信に失敗しました。");
        Assert.True(status.TryDequeueNotification(out _));
    }

    [Fact]
    public void Keeps_only_recent_notifications()
    {
        var status = new GatewayStatus();

        for (var i = 0; i < 15; i++)
        {
            status.MarkSerialDisconnected($"理由 {i}");
        }

        var messages = new List<string>();
        while (status.TryDequeueNotification(out var notification))
        {
            messages.Add(notification.Message);
        }

        Assert.Equal(10, messages.Count);
        Assert.Contains("理由 14", messages[^1]);
    }

    [Fact]
    public void Truncates_long_notifications()
    {
        var status = new GatewayStatus();

        status.MarkSerialDisconnected(new string('x', 500));

        Assert.True(status.TryDequeueNotification(out var notification));
        Assert.True(notification.Message.Length <= 201);
    }
}
