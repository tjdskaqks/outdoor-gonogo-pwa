using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Data;

public interface IConditionSource
{
    Task<IReadOnlyList<ConditionSnapshot>> FetchAsync(DateTimeOffset hour, CancellationToken ct = default);
}
