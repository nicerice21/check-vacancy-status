using System.Threading.Channels;
using System.Windows.Forms;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Gateway;

/// <summary>
/// ゲートウェイのエントリポイント。
/// 既定ではタスクトレイに常駐し、<c>--console</c> 指定時はコンソール、
/// Windows サービスとして起動された場合はサービスとして動作する。
/// </summary>
internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\VacancyGateway.Tray";

    [STAThread]
    private static void Main(string[] args)
    {
        var mode = ResolveMode(args);
        var hostArgs = args.Where(arg => !IsConsoleFlag(arg)).ToArray();

        if (mode == RunMode.Console)
        {
            ConsoleSupport.AttachToParentConsole();
        }
        else
        {
            // ログオン時の自動起動では作業ディレクトリが System32 になるため、
            // 設定・ログ・退避ファイルを exe と同じフォルダー基準で扱う。
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        }

        var builder = Host.CreateApplicationBuilder(hostArgs);

        // Windows サービスとして実行された場合のライフタイム設定（§5.6）。
        if (OperatingSystem.IsWindows())
        {
            builder.Services.AddWindowsService(options => options.ServiceName = "VacancyGateway");
        }

        // 標準出力に加えてファイルへもログを出力する（§5.6）。
        var logPath = Path.GetFullPath(builder.Configuration["FileLogPath"] ?? "gateway.log");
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
        builder.Services.AddSingleton<GatewayStatus>();

        builder.Services.AddHostedService<SerialReceiver>();
        builder.Services.AddHostedService<IngestSender>();

        using var host = builder.Build();

        if (mode == RunMode.Tray)
        {
            RunTray(host, logPath);
        }
        else
        {
            host.Run();
        }
    }

    /// <summary>起動方法を決める。サービスとして起動されていれば常にサービスを優先する。</summary>
    private static RunMode ResolveMode(string[] args)
    {
        if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
        {
            return RunMode.Service;
        }

        // Windows 以外では従来どおりコンソールで動かす。
        if (!OperatingSystem.IsWindows() || args.Any(IsConsoleFlag))
        {
            return RunMode.Console;
        }

        return RunMode.Tray;
    }

    private static bool IsConsoleFlag(string arg)
        => string.Equals(arg, "--console", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// タスクトレイ常駐で Host を動かす。トレイの「終了」でメッセージループを抜け、
    /// その後で Host を安全に停止する。
    /// </summary>
    private static void RunTray(IHost host, string logPath)
    {
        ApplicationConfiguration.Initialize();

        // 二重起動するとシリアルポートを奪い合うため、1 ユーザー 1 プロセスに制限する。
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show(
                "空室状態監視ゲートウェイは既に起動しています。タスクトレイのアイコンを確認してください。",
                "空室状態監視",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var logger = host.Services.GetRequiredService<ILogger<TrayApplicationContext>>();

        try
        {
            host.Start();
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "ゲートウェイを開始できませんでした。");
            MessageBox.Show(
                $"ゲートウェイを開始できませんでした。{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "空室状態監視",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var status = host.Services.GetRequiredService<GatewayStatus>();

        using (var context = new TrayApplicationContext(status, logPath, logger))
        {
            Application.Run(context);
        }

        try
        {
            host.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ゲートウェイの停止中にエラーが発生しました。");
        }
    }
}

internal enum RunMode
{
    Tray,
    Console,
    Service,
}
