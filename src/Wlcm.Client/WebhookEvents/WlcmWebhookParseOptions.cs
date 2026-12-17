namespace Wlcm;

/// <summary>Options for <see cref="WlcmWebhookParser"/>.</summary>
public sealed class WlcmWebhookParseOptions
{
    private readonly TimeSpan? _maxAge;

    /// <summary>
    /// The largest accepted distance between the event's <c>timestamp</c> and the current time, in either
    /// direction. <see langword="null"/> (the default) turns the check off. A limit guards against replayed
    /// webhooks; the timestamp is signed, so it cannot be changed without the secret.
    /// </summary>
    /// <remarks>
    /// An event outside the limit fails with <see cref="WlcmWebhookError.Expired"/>, which the ASP.NET Core endpoint
    /// answers with <c>401</c>, and WLCM does not retry a <c>401</c>: that event is lost. WLCM resends payment
    /// webhooks for about 31 minutes (60, 120, 240, 480 and 960 s), so a short limit drops genuine retries. Keep the
    /// check off (<see langword="null"/>) or set at least one hour, and dedupe events instead.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    public TimeSpan? MaxAge
    {
        get => _maxAge;
        init
        {
            if (value is { } maxAge)
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxAge, TimeSpan.Zero, nameof(MaxAge));
            }

            _maxAge = value;
        }
    }
}
