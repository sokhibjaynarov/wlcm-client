namespace Wlcm;

internal static class WlcmPaths
{
    public const string Onboarding = "/api/v1/partners/onboarding/";

    public static readonly IReadOnlyList<string> OnboardingCandidates =
    [
        "/api/v1/partners/onboarding/",
        "/partners/onboarding/",
        "/api/v1/onboarding/",
    ];

    public const string Me = "/api/v1/partners/me";
    public const string Checkout = "/api/v1/integrations/checkout";
    public const string Orders = "/api/v1/integrations/orders";
    public const string GenerateLink = "/api/v1/integrations/generate/link";
    public const string Subscriptions = "/api/v1/subscriptions";
    public const string Fiscalization = "/api/v1/fiscalization";
    public const string FiscalizationRegister = "/api/v1/fiscalization/register";
    public const string Webhooks = "/api/v1/partners/me/webhooks";

    /// <summary>An order action path, e.g. <c>status</c> or <c>cancel</c>.</summary>
    public static string Order(long id, string action) => $"{Orders}/{id}/{action}";

    public static string PaymentProviders(long partnerId) => $"/api/v1/integrations/partners/{partnerId}/payment-providers";

    public static string Subscription(long id, string? action = null) => Child(Subscriptions, id, action);

    public static string Split(long paymentId) => $"/api/v1/payments/{paymentId}/split";

    public static string Webhook(long id, string? action = null) => Child(Webhooks, id, action);

    private static string Child(string root, long id, string? action)
        => action is null ? $"{root}/{id}" : $"{root}/{id}/{action}";
}
