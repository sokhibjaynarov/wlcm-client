namespace Wlcm.AspNetCore;

/// <summary>
/// Receives verified WLCM webhook events. Resolved from the request scope. Throwing makes the endpoint answer
/// <c>500</c>, so WLCM retries the delivery; return normally once the event is stored.
/// </summary>
public interface IWlcmWebhookHandler
{
    /// <summary>Handles a verified payment event. Webhooks can repeat: make this idempotent.</summary>
    /// <param name="e">The verified event.</param>
    /// <param name="ct">Cancelled when the request is aborted.</param>
    Task HandlePaymentAsync(WlcmPaymentEvent e, CancellationToken ct);

    /// <summary>Handles a verified subscription event. Webhooks can repeat: make this idempotent.</summary>
    /// <param name="e">The verified event.</param>
    /// <param name="ct">Cancelled when the request is aborted.</param>
    Task HandleSubscriptionAsync(WlcmSubscriptionEvent e, CancellationToken ct);
}
