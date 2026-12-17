namespace Wlcm;

/// <summary>Why an incoming webhook was refused.</summary>
public enum WlcmWebhookError
{
    /// <summary>
    /// The body is not valid UTF-8 JSON or not a JSON object. Raised only before the signature is verified, so the
    /// request is unauthenticated input (the ASP.NET Core endpoint answers <c>400</c>).
    /// </summary>
    MalformedJson,

    /// <summary>The <c>signature</c> field is absent or not a string.</summary>
    MissingSignature,

    /// <summary>A field that takes part in the signature is absent (or is an object or array).</summary>
    MissingSignedField,

    /// <summary>The signature does not match.</summary>
    InvalidSignature,

    /// <summary>The signature is valid but the event's timestamp is outside <see cref="WlcmWebhookParseOptions.MaxAge"/>.</summary>
    Expired,

    /// <summary>
    /// The signature is valid, but a signed field cannot be converted to its type (for example a non-numeric
    /// <c>order_id</c>). The event is genuine, so the ASP.NET Core endpoint answers <c>500</c>: WLCM retries it and the
    /// failure shows in WLCM's delivery log.
    /// </summary>
    InvalidPayload,
}

/// <summary>
/// An incoming webhook failed verification or parsing. The message names only the error kind: it never carries
/// the body, the secret, the signature or any field value.
/// </summary>
public sealed class WlcmWebhookException : Exception
{
    /// <summary>Creates the exception for <paramref name="error"/>.</summary>
    public WlcmWebhookException(WlcmWebhookError error)
        : base($"The WLCM webhook was refused: {error}.") => Error = error;

    /// <summary>The kind of failure.</summary>
    public WlcmWebhookError Error { get; }
}
