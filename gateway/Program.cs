using System.Threading.Channels;
using Gateway;

var builder = Host.CreateApplicationBuilder(args);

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
