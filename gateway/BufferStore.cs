using Microsoft.Extensions.Options;

namespace Gateway;

/// <summary>
/// 送信に失敗したデータを JSON Lines で退避する（詳細設計書 §5.3）。
/// 起動時に <see cref="IngestSender"/> が読み出して再送する。
/// </summary>
public sealed class BufferStore
{
    private readonly string _path;
    private readonly ILogger<BufferStore> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public BufferStore(IOptions<GatewayOptions> options, ILogger<BufferStore> logger)
    {
        _path = options.Value.BufferFile;
        _logger = logger;
    }

    /// <summary>退避ファイルの絶対パス。</summary>
    public string Path => System.IO.Path.GetFullPath(_path);

    public async Task AppendAsync(IngestPayload payload, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var line = System.Text.Json.JsonSerializer.Serialize(payload, IngestClient.JsonOptions);
            await File.AppendAllTextAsync(Path, line + Environment.NewLine, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>退避済みデータを先頭から読み出す。壊れた行は読み飛ばす。</summary>
    public async Task<IReadOnlyList<IngestPayload>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(Path))
        {
            return [];
        }

        var items = new List<IngestPayload>();
        foreach (var line in await File.ReadAllLinesAsync(Path, cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var payload = System.Text.Json.JsonSerializer.Deserialize<IngestPayload>(line, IngestClient.JsonOptions);
                if (payload is not null)
                {
                    items.Add(payload);
                }
            }
            catch (System.Text.Json.JsonException ex)
            {
                _logger.LogWarning(ex, "退避ファイルの行を読み飛ばします。");
            }
        }

        return items;
    }

    public async Task ReplaceAsync(IEnumerable<IngestPayload> payloads, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var lines = payloads
                .Select(p => System.Text.Json.JsonSerializer.Serialize(p, IngestClient.JsonOptions))
                .ToArray();

            if (lines.Length == 0)
            {
                File.Delete(Path);
                return;
            }

            await File.WriteAllLinesAsync(Path, lines, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}
