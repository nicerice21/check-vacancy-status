using System.IO.Ports;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Gateway;

/// <summary>
/// MONOSTICK のシリアル出力を受信し、解析できたパケットをキューへ流す。
/// シリアルが切断された場合は 5 秒待って再接続する。
/// </summary>
public sealed class SerialReceiver : BackgroundService
{
    private readonly GatewayOptions _options;
    private readonly TweliteParser _parser;
    private readonly Channel<TwelitePacket> _channel;
    private readonly ILogger<SerialReceiver> _logger;

    public SerialReceiver(
        IOptions<GatewayOptions> options,
        TweliteParser parser,
        Channel<TwelitePacket> channel,
        ILogger<SerialReceiver> logger)
    {
        _options = options.Value;
        _parser = parser;
        _channel = channel;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var port = OpenPort();
                port.Open();
                _logger.LogInformation("シリアルポート {Port} を開きました。", _options.Serial.PortName);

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
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private SerialPort OpenPort()
        => new(_options.Serial.PortName, _options.Serial.BaudRate, Parity.None, 8, StopBits.One)
        {
            NewLine = "\r\n",
            ReadTimeout = 1000,
        };
}
