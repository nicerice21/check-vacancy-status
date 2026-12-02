namespace Gateway;

/// <summary>
/// タスクトレイに表示する稼働状況。受信・送信サービスが更新し、UI が参照する。
/// 状態が戻ったときに同じ通知を繰り返さないよう、変化時のみ通知を積む。
/// </summary>
public sealed class GatewayStatus
{
    private const int MaxNotifications = 10;
    private const int MaxNotificationLength = 200;

    private readonly object _gate = new();
    private readonly Queue<GatewayNotification> _notifications = new();

    private bool _serialConnected;
    private bool _sendFailing;
    private string? _serialPort;
    private string? _lastError;
    private DateTimeOffset? _lastErrorAt;
    private DateTimeOffset? _lastPacketAt;
    private DateTimeOffset? _lastSentAt;

    /// <summary>シリアルポートを開けた（または再接続できた）ことを記録する。</summary>
    public void MarkSerialConnected(string portName)
    {
        lock (_gate)
        {
            if (_serialConnected && string.Equals(_serialPort, portName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _serialConnected = true;
            _serialPort = portName;
            Enqueue($"MONOSTICK に接続しました（{portName}）。", isError: false);
        }
    }

    /// <summary>シリアルポートを利用できないことを記録する。</summary>
    public void MarkSerialDisconnected(string reason)
    {
        lock (_gate)
        {
            var wasConnected = _serialConnected;
            var previousError = _lastError;
            _serialConnected = false;
            _serialPort = null;
            _lastError = reason;
            _lastErrorAt = DateTimeOffset.Now;

            // 同じ理由で 5 秒ごとに再試行している間は通知しない。
            if (!wasConnected && string.Equals(previousError, reason, StringComparison.Ordinal))
            {
                return;
            }

            Enqueue(
                wasConnected
                    ? $"MONOSTICK との接続が切れました。再接続します。{reason}"
                    : $"MONOSTICK を開けません。再接続します。{reason}",
                isError: true);
        }
    }

    /// <summary>パケットを受信したことを記録する。</summary>
    public void MarkPacketReceived(DateTimeOffset receivedAt)
    {
        lock (_gate)
        {
            _lastPacketAt = receivedAt;
        }
    }

    /// <summary>ingest への送信に成功したことを記録する。</summary>
    public void MarkSent(DateTimeOffset sentAt)
    {
        lock (_gate)
        {
            _lastSentAt = sentAt;
            _sendFailing = false;
        }
    }

    /// <summary>ingest への送信が失敗し続けていることを記録する。</summary>
    public void MarkSendFailed(string reason)
    {
        lock (_gate)
        {
            _lastError = reason;
            _lastErrorAt = DateTimeOffset.Now;

            // 失敗が続く間は毎パケット通知しない。成功すると _sendFailing が戻る。
            if (_sendFailing)
            {
                return;
            }

            _sendFailing = true;
            Enqueue(reason, isError: true);
        }
    }

    /// <summary>現在の状況のスナップショットを返す。</summary>
    public GatewayStatusSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new GatewayStatusSnapshot(
                _serialConnected,
                _sendFailing,
                _serialPort,
                _lastPacketAt,
                _lastSentAt,
                _lastError,
                _lastErrorAt);
        }
    }

    /// <summary>未表示の通知を取り出す。なければ false。</summary>
    public bool TryDequeueNotification([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GatewayNotification? notification)
    {
        lock (_gate)
        {
            return _notifications.TryDequeue(out notification);
        }
    }

    private void Enqueue(string message, bool isError)
    {
        if (message.Length > MaxNotificationLength)
        {
            message = message[..MaxNotificationLength] + "…";
        }

        while (_notifications.Count >= MaxNotifications)
        {
            _notifications.Dequeue();
        }

        _notifications.Enqueue(new GatewayNotification(message, isError));
    }
}

/// <summary>タスクトレイのバルーンに出す通知。</summary>
public sealed record GatewayNotification(string Message, bool IsError);

/// <summary>タスクトレイ表示用の、ある時点の稼働状況。</summary>
public sealed record GatewayStatusSnapshot(
    bool IsSerialConnected,
    bool IsSendFailing,
    string? SerialPort,
    DateTimeOffset? LastPacketAt,
    DateTimeOffset? LastSentAt,
    string? LastError,
    DateTimeOffset? LastErrorAt);
