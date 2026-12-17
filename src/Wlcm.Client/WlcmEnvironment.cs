namespace Wlcm;

/// <summary>The WLCM environment a client talks to.</summary>
public enum WlcmEnvironment
{
    /// <summary>Test environment (<c>https://apidev.wlcm.uz/</c>).</summary>
    Sandbox,

    /// <summary>Live environment (<c>https://api.wlcm.uz/</c>).</summary>
    Production,
}

/// <summary>Well-known WLCM addresses.</summary>
public static class WlcmEnvironments
{
    private static readonly Uri SandboxAddress = new("https://apidev.wlcm.uz/");
    private static readonly Uri ProductionAddress = new("https://api.wlcm.uz/");

    /// <summary>Returns the default base address of <paramref name="env"/>.</summary>
    public static Uri DefaultBaseAddress(WlcmEnvironment env) => env switch
    {
        WlcmEnvironment.Sandbox => SandboxAddress,
        WlcmEnvironment.Production => ProductionAddress,
        _ => throw new ArgumentOutOfRangeException(nameof(env), env, "Unknown WLCM environment."),
    };
}
