using System.Runtime.InteropServices;

namespace Gateway;

/// <summary>
/// WinExe としてビルドしたアプリを <c>--console</c> で起動したとき、
/// 呼び出し元のターミナルへ標準出力・標準エラーを繋ぐ。
/// </summary>
internal static class ConsoleSupport
{
    private const uint AttachParentProcess = 0xFFFFFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(uint dwProcessId);

    public static void AttachToParentConsole()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            // 既にコンソールへ接続済みの場合は失敗するが、そのまま出力できる。
            if (!AttachConsole(AttachParentProcess))
            {
                return;
            }

            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError()) { AutoFlush = true });
        }
        catch (IOException)
        {
            // コンソールがなくてもファイルログは残るため、続行する。
        }
    }
}
