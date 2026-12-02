using System.Text;

namespace Gateway;

/// <summary>
/// 標準出力に加えてファイル（既定: gateway.log）へログを追記する簡易プロバイダ。
/// 詳細設計書 §5.6 の「標準出力＋ファイル」に対応する。
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly StreamWriter _writer;
    private readonly object _gate = new();

    public FileLoggerProvider(string path)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        _writer = new StreamWriter(
            new FileStream(fullPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true,
        };
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, _writer, _gate);

    public void Dispose() => _writer.Dispose();

    private sealed class FileLogger : ILogger
    {
        private readonly string _category;
        private readonly StreamWriter _writer;
        private readonly object _gate;

        public FileLogger(string category, StreamWriter writer, object gate)
        {
            _category = category;
            _writer = writer;
            _gate = gate;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz} [{logLevel}] {_category}: {formatter(state, exception)}";

            try
            {
                lock (_gate)
                {
                    _writer.WriteLine(line);
                    if (exception is not null)
                    {
                        _writer.WriteLine(exception);
                    }
                }
            }
            catch (IOException)
            {
                // ログ出力の失敗でサービスを止めない。
            }
        }
    }
}
