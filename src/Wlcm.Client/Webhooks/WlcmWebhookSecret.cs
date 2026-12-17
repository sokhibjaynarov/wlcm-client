using System.Security.Cryptography;

namespace Wlcm.Webhooks;

/// <summary>Generates webhook signing secrets.</summary>
public static class WlcmWebhookSecret
{
    /// <summary>Returns 32 random bytes as 64 lowercase hex characters.</summary>
    public static string Generate() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
}
