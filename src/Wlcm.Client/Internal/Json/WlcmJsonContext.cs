using System.Text.Json.Serialization;
using Wlcm.Onboarding;

namespace Wlcm;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OnboardingValidationResponse))]
[JsonSerializable(typeof(OnboardingRegisterRequest))]
[JsonSerializable(typeof(OnboardingRegisterResponse))]
internal sealed partial class WlcmJsonContext : JsonSerializerContext;
