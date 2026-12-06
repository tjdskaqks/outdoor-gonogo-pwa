using System.Text.Json.Serialization;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ConditionSnapshot))]
public sealed partial class AppJsonContext : JsonSerializerContext;
