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
public sealed partial class AppJsonContext : JsonSerializerContext;
