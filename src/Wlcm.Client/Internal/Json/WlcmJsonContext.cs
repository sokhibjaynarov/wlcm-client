using System.Text.Json.Serialization;
using Wlcm.Checkout;
using Wlcm.Fiscalization;
using Wlcm.Onboarding;
using Wlcm.Orders;
using Wlcm.Partner;
using Wlcm.Split;
using Wlcm.Subscriptions;
using Wlcm.Webhooks;

namespace Wlcm;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    Converters = [typeof(WlcmDateTimeOffsetConverter)])]
[JsonSerializable(typeof(OnboardingValidationResponse))]
[JsonSerializable(typeof(OnboardingRegisterRequest))]
[JsonSerializable(typeof(OnboardingRegisterResponse))]
[JsonSerializable(typeof(WlcmPartner))]
[JsonSerializable(typeof(CheckoutBody))]
[JsonSerializable(typeof(WlcmCheckout))]
[JsonSerializable(typeof(CreateOrderBody))]
[JsonSerializable(typeof(GenerateLinkBody))]
[JsonSerializable(typeof(CancelOrderResponse))]
[JsonSerializable(typeof(WlcmOrder))]
[JsonSerializable(typeof(WlcmOrderInfo))]
[JsonSerializable(typeof(WlcmPaymentLink))]
[JsonSerializable(typeof(WlcmPaymentProviders))]
[JsonSerializable(typeof(CreateSubscriptionBody))]
[JsonSerializable(typeof(ChargeBody))]
[JsonSerializable(typeof(WlcmSubscription))]
[JsonSerializable(typeof(WlcmCharge))]
[JsonSerializable(typeof(WlcmSubscriptionFiscalReceipt))]
[JsonSerializable(typeof(CreateWebhookBody))]
[JsonSerializable(typeof(UpdateWebhookBody))]
[JsonSerializable(typeof(WlcmWebhook))]
[JsonSerializable(typeof(WlcmWebhookDeliveryPage))]
[JsonSerializable(typeof(RegisterFiscalBody))]
[JsonSerializable(typeof(WlcmFiscalReceipt))]
[JsonSerializable(typeof(WlcmFiscalRegistration))]
[JsonSerializable(typeof(SplitBody))]
[JsonSerializable(typeof(WlcmSplitResult))]
internal sealed partial class WlcmJsonContext : JsonSerializerContext;
