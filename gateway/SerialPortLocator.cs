using System.Management;

namespace Gateway;

/// <summary>
/// MONOSTICK（FTDI の USB シリアル）の COM ポートを探す。
/// Bluetooth の仮想 COM ポートなど、関係のないポートを開かないための補助。
/// </summary>
public static class SerialPortLocator
{
    private const string FtdiVendorId = "VID_0403";

    /// <summary>MONOSTICK の COM ポートを返す。見つからなければ null（Windows 以外も null）。</summary>
    public static string? FindMonostickPort()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                $"SELECT DeviceID, Name FROM Win32_PnPEntity WHERE DeviceID LIKE '%{FtdiVendorId}%'");

            using var results = searcher.Get();
            foreach (ManagementBaseObject device in results)
            {
                using (device)
                {
                    var name = device["Name"]?.ToString();
                    if (name is not null && TryExtractPortName(name, out var portName))
                    {
                        return portName;
                    }
                }
            }
        }
        catch (ManagementException)
        {
            // WMI が利用できない環境では自動検出しない。
        }

        return null;
    }

    /// <summary>"USB Serial Port (COM9)" のような名前から "COM9" を取り出す。</summary>
    public static bool TryExtractPortName(string deviceName, out string portName)
    {
        var start = deviceName.LastIndexOf("(COM", StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            portName = string.Empty;
            return false;
        }

        var end = deviceName.IndexOf(')', start);
        if (end < 0)
        {
            portName = string.Empty;
            return false;
        }

        portName = deviceName[(start + 1)..end];
        return true;
    }
}
