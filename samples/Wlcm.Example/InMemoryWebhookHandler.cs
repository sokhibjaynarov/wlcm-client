using Wlcm.AspNetCore;

namespace Wlcm.Example;

/// <summary>
/// Keeps the last <see cref="Capacity"/> verified webhook events in memory. Copy this pattern: webhooks can repeat,
/// so the handler must be idempotent. Register it as a singleton, or replace the list with your database and a
/// unique key on the dedupe key.
/// </summary>
public sealed class InMemoryWebhookHandler : IWlcmWebhookHandler
{
    /// <summary>The number of events kept.</summary>
    public const int Capacity = 50;

    private readonly object _gate = new();
    private readonly LinkedList<(string Key, ReceivedEvent Event)> _events = new();
    private readonly HashSet<string> _seen = [];

    /// <inheritdoc />
    public Task HandlePaymentAsync(WlcmPaymentEvent e, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(e);
        Add(
            $"payment:{e.OrderId}:{e.PaymentId}:{(int)e.State}",
            new ReceivedEvent("payment", e.State.ToString(), e.OrderId, e.PaymentId, null, e.OccurredAt));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task HandleSubscriptionAsync(WlcmSubscriptionEvent e, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(e);
        Add(
            $"subscription:{e.SubscriptionId}:{e.Event.Value}:{e.PaymentId}",
            new ReceivedEvent(e.Event.Value, e.Status, null, e.PaymentId, e.SubscriptionId, e.OccurredAt));
        return Task.CompletedTask;
    }

    /// <summary>Returns the stored events, newest first.</summary>
    /// <returns>A snapshot of the stored events.</returns>
    public IReadOnlyList<ReceivedEvent> Snapshot()
    {
        lock (_gate)
        {
            return [.. _events.Select(x => x.Event)];
        }
    }

    private void Add(string dedupeKey, ReceivedEvent received)
    {
        lock (_gate)
        {
            if (!_seen.Add(dedupeKey))
            {
                return;
            }

            _events.AddFirst((dedupeKey, received));
            if (_events.Count > Capacity)
            {
                // Forget the dedupe key of the evicted event too, so the set stays bounded.
                _seen.Remove(_events.Last!.Value.Key);
                _events.RemoveLast();
            }
        }
    }
}

/// <summary>What <c>GET /webhooks/received</c> shows: the kind, ids and status only (no amount, no card).</summary>
/// <param name="Kind"><c>payment</c> or the subscription event name.</param>
/// <param name="Status">The payment state or the subscription status.</param>
/// <param name="OrderId">The WLCM order id (payment events).</param>
/// <param name="PaymentId">The WLCM payment id.</param>
/// <param name="SubscriptionId">The WLCM subscription id (subscription events).</param>
/// <param name="OccurredAt">When WLCM sent the event.</param>
public sealed record ReceivedEvent(
    string Kind,
    string? Status,
    long? OrderId,
    long? PaymentId,
    long? SubscriptionId,
    DateTimeOffset OccurredAt);
