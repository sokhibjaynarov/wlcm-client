namespace Wlcm.Onboarding;

/// <summary>Outcome of a successful onboarding registration.</summary>
/// <param name="Id">Partner id; <see langword="null"/> when WLCM's answer carries no readable one.</param>
/// <param name="Name">Registered partner name.</param>
/// <param name="Credentials">Issued credentials; the secret is shown only once by WLCM.</param>
public sealed record WlcmOnboardingResult(long? Id, string Name, WlcmCredentials Credentials);
