using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Gateway;

/// <summary>
/// キューからパケットを取り出し、ingest API へ送信する。
/// 失敗時は指数バックオフでリトライし、最終的に失敗したら退避ファイルへ書き出す。
/// </summary>
public sealed class IngestSender : BackgroundService
{
    private readonly GatewayOptions _options;
    private readonly Channel<TwelitePacket> _channel;
    private readonly IngestClient _client;
    private readonly BufferStore _buffer;
    private readonly GatewayStatus _status;
    private readonly ILogger<IngestSender> _logger;

    public IngestSender(
        IOptions<GatewayOptions> options,
        Channel<TwelitePacket> channel,
        IngestClient client,
        BufferStore buffer,
        GatewayStatus status,
        ILogger<IngestSender> logger)
    {
        _options = options.Value;
        _channel = channel;
        _client = client;
        _buffer = buffer;
        _status = status;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ResendBufferAsync(stoppingToken);

        await foreach (var packet in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            var payload = new IngestPayload(
                DeviceId: packet.Lid.ToString("D2"),
                RoomId: _options.Room.RoomId,
                State: packet.State,
                BatteryMv: packet.BatteryMv,
                Lqi: packet.Lqi,
                SentAt: packet.ReceivedAt);

            if (await SendWithRetryAsync(payload, stoppingToken))
            {
                continue;
            }

            _logger.LogWarning("ingest への送信を断念し、退避ファイルへ書き出します: {File}", _buffer.Path);
            _status.MarkSendFailed("ingest への送信に失敗しました。ネットワークまたは Azure の設定を確認してください。");
            await _buffer.AppendAsync(payload, stoppingToken);
        }
    }

    /// <summary>起動時に退避ファイルの内容を再送する。</summary>
    private async Task ResendBufferAsync(CancellationToken cancellationToken)
    {
        var pending = await _buffer.ReadAllAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        _logger.LogInformation("退避データ {Count} 件を再送します。", pending.Count);

        var remaining = new List<IngestPayload>();
        for (var i = 0; i < pending.Count; i++)
        {
            if (!await SendWithRetryAsync(pending[i], cancellationToken))
            {
                remaining.AddRange(pending.Skip(i));
                break;
            }
        }

        await _buffer.ReplaceAsync(remaining, cancellationToken);
    }

    private async Task<bool> SendWithRetryAsync(IngestPayload payload, CancellationToken cancellationToken)
    {
        var attempts = Math.Max(1, _options.Retry.MaxAttempts);

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            if (await _client.SendAsync(payload, cancellationToken))
            {
                _status.MarkSent(DateTimeOffset.Now);
                return true;
            }

            if (attempt == attempts)
            {
                break;
            }

            var backoff = _options.Retry.BackoffSeconds;
            var seconds = backoff.Length == 0 ? 1 : backoff[Math.Min(attempt - 1, backoff.Length - 1)];
            _logger.LogInformation(
                "送信をリトライします（{Attempt}/{Attempts}、{Seconds} 秒後）。",
                attempt + 1,
                attempts,
                seconds);

            await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken);
        }

        return false;
    }
}
