using OutdoorGoNoGo.App.Domain;

namespace OutdoorGoNoGo.App.Push;

public enum PushSendResult
{
    Sent,
    Gone,
    Failed
}

public sealed record PushSubscriptionRecord(
    string Endpoint,
    string P256dh,
    string Auth,
    string SpotId,
    Activity Activity,
    Verdict? LastVerdict,
    DateTimeOffset CreatedAt);

public sealed record PushAlertJob(
    PushSubscriptionRecord Subscription,
    Verdict PreviousVerdict,
    Verdict CurrentVerdict,
    string Title,
    string Body,
    string Url);

public sealed record PushPayloadDto(string Title, string Body, string Url);

public sealed record PushSubscribeRequest(
    string Endpoint,
    string P256dh,
    string Auth,
    string SpotId,
    string Activity);

public sealed record PushUnsubscribeRequest(string Endpoint);

public sealed record VapidPublicKeyResponse(string PublicKey, bool Enabled);

public interface IWebPushClient
{
    Task<PushSendResult> SendAsync(PushSubscriptionRecord subscription, string payloadJson, CancellationToken ct = default);
}
