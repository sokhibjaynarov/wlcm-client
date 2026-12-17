using System.Text.Json.Serialization;
using Wlcm.Onboarding;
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
internal sealed partial class WlcmJsonContext : JsonSerializerContext;
