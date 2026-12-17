namespace Wlcm;

/// <summary>Options for <see cref="WlcmWebhookParser"/>.</summary>
public sealed class WlcmWebhookParseOptions
{
    /// <summary>
    /// The largest accepted distance between the event's <c>timestamp</c> and the current time, in either
    /// direction. <see langword="null"/> (the default) turns the check off. A limit guards against replayed
    /// webhooks; the timestamp is signed, so it cannot be changed without the secret.
    /// </summary>
    public TimeSpan? MaxAge { get; init; }
}
