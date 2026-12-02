using System.Threading.Channels;
using Gateway;

var builder = Host.CreateApplicationBuilder(args);

// Windows サービスとして実行された場合のライフタイム設定（§5.6）。
// コンソール実行時はそのまま動作する。
if (OperatingSystem.IsWindows())
{
    builder.Services.AddWindowsService(options => options.ServiceName = "VacancyGateway");
}

// 標準出力に加えてファイルへもログを出力する（§5.6）。
var logPath = builder.Configuration["FileLogPath"] ?? "gateway.log";
builder.Logging.AddProvider(new FileLoggerProvider(logPath));

// 設定（appsettings.json / 環境変数 / ユーザーシークレット）をバインドする。
builder.Services.Configure<GatewayOptions>(builder.Configuration);

// 受信サービスと送信サービスの間を繋ぐキュー。
builder.Services.AddSingleton(
    Channel.CreateUnbounded<TwelitePacket>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        }));

builder.Services.AddSingleton<TweliteParser>();
builder.Services.AddSingleton<BufferStore>();
builder.Services.AddSingleton<IngestClient>();

builder.Services.AddHostedService<SerialReceiver>();
builder.Services.AddHostedService<IngestSender>();

var host = builder.Build();
host.Run();
