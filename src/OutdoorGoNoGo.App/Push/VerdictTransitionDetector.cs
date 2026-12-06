using OutdoorGoNoGo.App.Data;
using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Push;

public sealed class VerdictTransitionDetector(
    SqlitePushSubscriptionStore subscriptionStore,
    SqliteSnapshotStore snapshotStore,
    PushNotificationQueue queue,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan KstOffset = TimeSpan.FromHours(9);

    public async Task<int> DetectAndEnqueueAsync(CancellationToken ct = default)
    {
        var subscriptions = await subscriptionStore.GetAllAsync(ct);
        if (subscriptions.Count == 0)
        {
            return 0;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var nowKst = nowUtc.ToOffset(KstOffset);
        var currentHourUtc = new DateTimeOffset(
            nowUtc.UtcDateTime.Year,
            nowUtc.UtcDateTime.Month,
            nowUtc.UtcDateTime.Day,
            nowUtc.UtcDateTime.Hour,
            0,
            0,
            TimeSpan.Zero);

        var enqueued = 0;
        foreach (var sub in subscriptions)
        {
            ct.ThrowIfCancellationRequested();
            if (!SpotCatalog.ById.TryGetValue(sub.SpotId, out var spot))
            {
                continue;
            }

            var snapshot = await snapshotStore.GetAsync(spot.Id, currentHourUtc, ct);
            if (snapshot is null)
            {
                continue;
            }

            var report = VerdictEngine.Evaluate(sub.Activity, spot, snapshot, nowKst, nowUtc);
            var current = report.Verdict;

            if (sub.LastVerdict is { } previous && IsCriticalTransition(previous, current))
            {
                var activityLabel = Labels.ToActivityLabelKo(sub.Activity);
                var activitySlug = Labels.ToActivitySlug(sub.Activity);
                var title = current == Verdict.Go
                    ? $"[GO 전환] {spot.Name} {activityLabel} 출발 가능"
                    : $"[NO-GO 전환] {spot.Name} {activityLabel} 출발 불가";
                var body = report.TopFactors.Count > 0
                    ? report.TopFactors[0].MessageKo
                    : Labels.ToVerdictSummaryKo(current);
                var url = $"/v/{spot.Id}/{activitySlug}/now";

                await queue.EnqueueAsync(new PushAlertJob(sub, previous, current, title, body, url), ct);
                enqueued++;
            }

            if (sub.LastVerdict != current)
            {
                await subscriptionStore.UpdateLastVerdictAsync(sub.Endpoint, current, ct);
            }
        }

        return enqueued;
    }

    private static bool IsCriticalTransition(Verdict previous, Verdict current) =>
        (previous == Verdict.NoGo && current == Verdict.Go)
        || (previous == Verdict.Go && current == Verdict.NoGo);
}
