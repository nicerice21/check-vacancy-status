using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;

namespace Gateway;

/// <summary>
/// タスクトレイ常駐の UI。NotifyIcon のメニューから状況・ログを確認でき、終了もできる。
/// メッセージループ（<see cref="Application.Run()"/>）はこのクラスが回し、
/// Host（受信・送信サービス）はバックグラウンドで稼働する。
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private const int TooltipMaxLength = 63;

    private readonly GatewayStatus _status;
    private readonly string _logPath;
    private readonly ILogger<TrayApplicationContext> _logger;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _stateItem;
    private readonly ToolStripMenuItem _lastPacketItem;
    private readonly ToolStripMenuItem _lastSentItem;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Icon _icon;
    private readonly bool _ownsIcon;

    public TrayApplicationContext(
        GatewayStatus status,
        string logPath,
        ILogger<TrayApplicationContext> logger)
    {
        _status = status;
        _logPath = logPath;
        _logger = logger;
        (_icon, _ownsIcon) = LoadIcon();

        _stateItem = new ToolStripMenuItem("状態: 起動中") { Enabled = false };
        _lastPacketItem = new ToolStripMenuItem("最終受信: --") { Enabled = false };
        _lastSentItem = new ToolStripMenuItem("最終送信: --") { Enabled = false };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_stateItem);
        menu.Items.Add(_lastPacketItem);
        menu.Items.Add(_lastSentItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("ログを開く", null, (_, _) => OpenLog()));
        menu.Items.Add(new ToolStripMenuItem("ログのフォルダーを開く", null, (_, _) => OpenLogFolder()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("終了", null, (_, _) => ExitApplication()));

        _notifyIcon = new NotifyIcon
        {
            Icon = _icon,
            Text = "空室状態監視: 起動中",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.DoubleClick += (_, _) => OpenLog();

        _logger.LogInformation("タスクトレイに常駐しました。ログ: {Path}", _logPath);

        // 受信サービスは別スレッドで動くため、UI スレッドのタイマーで定期的に反映する。
        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => RefreshStatus();
        _timer.Start();

        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var snapshot = _status.GetSnapshot();
        var state = snapshot.IsSerialConnected
            ? $"接続中（{snapshot.SerialPort}）"
            : "未接続";
        if (snapshot.IsSendFailing)
        {
            state += "・送信エラー";
        }

        _stateItem.Text = $"状態: {state}";
        _lastPacketItem.Text = snapshot.LastPacketAt is { } receivedAt
            ? $"最終受信: {receivedAt.LocalDateTime:MM/dd HH:mm:ss}"
            : "最終受信: --";
        _lastSentItem.Text = snapshot.LastSentAt is { } sentAt
            ? $"最終送信: {sentAt.LocalDateTime:MM/dd HH:mm:ss}"
            : "最終送信: --";

        var tooltip = $"空室状態監視: {state}";
        _notifyIcon.Text = tooltip.Length > TooltipMaxLength ? tooltip[..TooltipMaxLength] : tooltip;

        while (_status.TryDequeueNotification(out var notification))
        {
            _notifyIcon.ShowBalloonTip(
                timeout: 5000,
                tipTitle: "空室状態監視",
                tipText: notification.Message,
                tipIcon: notification.IsError ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }
    }

    private void OpenLog()
    {
        try
        {
            if (File.Exists(_logPath))
            {
                Process.Start(new ProcessStartInfo(_logPath) { UseShellExecute = true });
                return;
            }

            OpenLogFolder();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ログを開けませんでした: {Path}", _logPath);
        }
    }

    private void OpenLogFolder()
    {
        try
        {
            var folder = Path.GetDirectoryName(_logPath)!;
            var arguments = File.Exists(_logPath) ? $"/select,\"{_logPath}\"" : $"\"{folder}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ログのフォルダーを開けませんでした: {Path}", _logPath);
        }
    }

    private void ExitApplication()
    {
        _logger.LogInformation("タスクトレイ常駐を終了します。");

        _timer.Stop();
        _timer.Dispose();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        if (_ownsIcon)
        {
            _icon.Dispose();
        }

        // Application.Run を抜け、Program 側で Host を停止する。
        ExitThread();
    }

    private static (Icon Icon, bool Owned) LoadIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } path
                && Icon.ExtractAssociatedIcon(path) is { } icon)
            {
                return (icon, true);
            }
        }
        catch (Exception)
        {
            // アイコンが取得できない場合は既定のアイコンを使う。
        }

        return (SystemIcons.Application, false);
    }
}
