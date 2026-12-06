using System.Text.Json.Serialization;
using OutdoorGoNoGo.App.Domain;
using OutdoorGoNoGo.App.Push;

namespace OutdoorGoNoGo.App.Data;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ConditionSnapshot))]
[JsonSerializable(typeof(PushPayloadDto))]
[JsonSerializable(typeof(PushSubscribeRequest))]
[JsonSerializable(typeof(PushUnsubscribeRequest))]
[JsonSerializable(typeof(VapidPublicKeyResponse))]
[JsonSerializable(typeof(HealthStatusResponse))]
[JsonSerializable(typeof(MapPointDto))]
[JsonSerializable(typeof(List<MapPointDto>))]
public sealed partial class AppJsonContext : JsonSerializerContext;

public sealed record HealthStatusResponse(string Status, DateTimeOffset UtcNow);

public sealed record MapPointDto(
    string Id,
    string Name,
    string SidoName,
    double Lat,
    double Lon,
    string Terrain,
    string PrimaryActivity,
    string Verdict,
    double? WindMs,
    double? TempC,
    double? WaveM,
    double? Pm25);
