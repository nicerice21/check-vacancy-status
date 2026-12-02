using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Gateway;

/// <summary>
/// ingest API への HTTP 送信を担当する。
/// </summary>
public sealed class IngestClient : IDisposable
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly AzureOptions _options;
    private readonly ILogger<IngestClient> _logger;

    public IngestClient(IOptions<GatewayOptions> options, ILogger<IngestClient> logger)
    {
        _options = options.Value.Azure;
        _logger = logger;
    }

    /// <summary>1 回だけ POST する。成功した場合のみ true。</summary>
    public async Task<bool> SendAsync(IngestPayload payload, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.IngestUrl))
        {
            _logger.LogError("Azure:IngestUrl が設定されていません。");
            return false;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, _options.IngestUrl)
        {
            Content = JsonContent.Create(payload, options: JsonOptions),
        };
        request.Headers.Add("X-API-Key", _options.ApiKey);

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            _logger.LogWarning(
                "ingest が {StatusCode} を返しました。",
                (int)response.StatusCode);
            return false;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
                                   && ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "ingest への送信に失敗しました。");
            return false;
        }
    }

    public void Dispose() => _http.Dispose();
}
