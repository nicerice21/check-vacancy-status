using System.IO.Ports;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Gateway;

/// <summary>
/// MONOSTICK のシリアル出力を受信し、解析できたパケットをキューへ流す。
/// ポート未設定時は FTDI（MONOSTICK）を自動検出し、Bluetooth 等の
/// 関係のないポートを開かないようにする。切断時は 5 秒待って再接続する。
/// </summary>
public sealed class SerialReceiver : BackgroundService
{
    private readonly GatewayOptions _options;
    private readonly TweliteParser _parser;
    private readonly Channel<TwelitePacket> _channel;
    private readonly GatewayStatus _status;
    private readonly ILogger<SerialReceiver> _logger;

    public SerialReceiver(
        IOptions<GatewayOptions> options,
        TweliteParser parser,
        Channel<TwelitePacket> channel,
        GatewayStatus status,
        ILogger<SerialReceiver> logger)
    {
        _options = options.Value;
        _parser = parser;
        _channel = channel;
        _status = status;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var portName = ResolvePortName();
                if (portName is null)
                {
                    // ポートが決まるまで 5 秒ごとに再試行する。
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                using var port = OpenPort(portName);
                port.Open();
                _logger.LogInformation("シリアルポート {Port} を開きました。", portName);
                _status.MarkSerialConnected(portName);

                while (!stoppingToken.IsCancellationRequested)
                {
                    string line;
                    try
                    {
                        line = port.ReadLine();
                    }
                    catch (TimeoutException)
                    {
                        continue;
                    }

                    if (!_parser.TryParse(line, out var packet))
                    {
                        _logger.LogDebug("解析できない行を破棄しました: {Line}", line);
                        continue;
                    }

                    _logger.LogInformation(
                        "受信: LID={Lid}, state={State}, battery={BatteryMv}mV, lqi={Lqi}, regular={Regular}",
                        packet.Lid,
                        packet.State,
                        packet.BatteryMv,
                        packet.Lqi,
                        packet.IsRegular);

                    _status.MarkPacketReceived(packet.ReceivedAt);
                    await _channel.Writer.WriteAsync(packet, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "シリアル受信に失敗しました。5 秒後に再接続します。");
                _status.MarkSerialDisconnected($"シリアル受信に失敗しました。{ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    /// <summary>
    /// 使用する COM ポートを決める。設定が優先で、未設定なら MONOSTICK を自動検出する。
    /// </summary>
    private string? ResolvePortName()
    {
        var configured = _options.Serial.PortName;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (IsAvailable(configured))
            {
                return configured;
            }

            _logger.LogError(
                "指定されたシリアルポート {Port} が見つかりません。利用可能なポート: {Ports}",
                configured,
                string.Join(", ", SerialPort.GetPortNames()));
            _status.MarkSerialDisconnected($"指定されたシリアルポート {configured} が見つかりません。");
            return null;
        }

        if (_options.Serial.AutoDetect)
        {
            var detected = SerialPortLocator.FindMonostickPort();
            if (detected is not null)
            {
                _logger.LogInformation("MONOSTICK（FTDI）を自動検出しました: {Port}", detected);
                return detected;
            }
        }

        _logger.LogError(
            "シリアルポートが未設定で、MONOSTICK も自動検出できませんでした。Serial:PortName を設定してください。利用可能なポート: {Ports}",
            string.Join(", ", SerialPort.GetPortNames()));
        _status.MarkSerialDisconnected("MONOSTICK が見つかりません。Serial:PortName を設定してください。");
        return null;
    }

    private static bool IsAvailable(string portName)
        => SerialPort.GetPortNames().Any(p => string.Equals(p, portName, StringComparison.OrdinalIgnoreCase));

    private SerialPort OpenPort(string portName)
        => new(portName, _options.Serial.BaudRate, Parity.None, 8, StopBits.One)
        {
            NewLine = "\r\n",
            ReadTimeout = 1000,
        };
}
