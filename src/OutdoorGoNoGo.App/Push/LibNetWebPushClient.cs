using System.Net;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;

namespace OutdoorGoNoGo.App.Push;

/// <summary>
/// Lib.Net.Http.WebPush(RFC 8291 AES128GCM 암호화 + RFC 8292 VAPID 인증) 기반 실 Web Push 어댑터.
/// </summary>
public sealed class LibNetWebPushClient(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<LibNetWebPushClient> logger) : IWebPushClient
{
    public const string ContentEncodingStandard = "aes128gcm";

    public async Task<PushSendResult> SendAsync(
        PushSubscriptionRecord subscription,
        string payloadJson,
        CancellationToken ct = default)
    {
        var publicKey = configuration["Vapid:PublicKey"];
        var privateKey = configuration["Vapid:PrivateKey"];
        var subject = configuration["Vapid:Subject"] ?? "mailto:admin@outdoor-gonogo.local";

        if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey))
        {
            logger.LogWarning("VAPID 키가 설정되지 않아 Web Push 발송을 건너뜁니다.");
            return PushSendResult.Failed;
        }

        var client = new PushServiceClient(httpClient)
        {
            DefaultAuthentication = new VapidAuthentication(publicKey, privateKey) { Subject = subject },
            DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid
        };

        var pushSub = new PushSubscription { Endpoint = subscription.Endpoint };
        pushSub.SetKey(PushEncryptionKeyName.P256DH, subscription.P256dh);
        pushSub.SetKey(PushEncryptionKeyName.Auth, subscription.Auth);

        // Lib.Net.Http.WebPush 3.x는 Lib.Net.Http.EncryptedContentEncoding을 통해 RFC 8291 aes128gcm으로 암호화 전송
        var message = new PushMessage(payloadJson)
        {
            Urgency = PushMessageUrgency.High,
            TimeToLive = 3600
        };

        try
        {
            await client.RequestPushMessageDeliveryAsync(pushSub, message, ct);
            return PushSendResult.Sent;
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            return PushSendResult.Gone;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Web Push 발송 실패(Encoding: {Encoding}, Endpoint: {Endpoint})", ContentEncodingStandard, subscription.Endpoint);
            return PushSendResult.Failed;
        }
    }
}
