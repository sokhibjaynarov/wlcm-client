using System.Text.Json.Serialization;
using Wlcm.Onboarding;
using Wlcm.Orders;
using Wlcm.Partner;

namespace Wlcm;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(WlcmDateTimeOffsetConverter)])]
[JsonSerializable(typeof(OnboardingValidationResponse))]
[JsonSerializable(typeof(OnboardingRegisterRequest))]
[JsonSerializable(typeof(OnboardingRegisterResponse))]
[JsonSerializable(typeof(WlcmPartner))]
[JsonSerializable(typeof(CreateOrderBody))]
[JsonSerializable(typeof(GenerateLinkBody))]
[JsonSerializable(typeof(CancelOrderResponse))]
[JsonSerializable(typeof(WlcmOrder))]
[JsonSerializable(typeof(WlcmOrderInfo))]
[JsonSerializable(typeof(WlcmPaymentLink))]
[JsonSerializable(typeof(WlcmPaymentProviders))]
internal sealed partial class WlcmJsonContext : JsonSerializerContext;
