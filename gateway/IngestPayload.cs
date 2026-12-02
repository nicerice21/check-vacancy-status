namespace Gateway;

/// <summary>
/// ingest API へ送るリクエスト本文。詳細設計書 §4.2.3 に対応する。
/// </summary>
public sealed record IngestPayload(
    string DeviceId,
    string RoomId,
    string State,
    int BatteryMv,
    int? Lqi,
    DateTimeOffset SentAt);
