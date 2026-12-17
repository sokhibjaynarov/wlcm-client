using System.Diagnostics.CodeAnalysis;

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

    /// <summary>
    /// Reads an environment from its name (<c>Sandbox</c> or <c>Production</c>, any letter case, surrounding white
    /// space ignored). Unlike <see cref="Enum.TryParse{TEnum}(string, bool, out TEnum)"/> it refuses numbers and
    /// lists: <c>"1"</c> and <c>"Sandbox,Production"</c> must never select the live environment.
    /// </summary>
    /// <param name="value">The text to read.</param>
    /// <param name="environment">The environment when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is the name of an environment.</returns>
    public static bool TryParse([NotNullWhen(true)] string? value, out WlcmEnvironment environment)
    {
        var text = value.AsSpan().Trim();
        foreach (var candidate in Enum.GetValues<WlcmEnvironment>())
        {
            if (text.Equals(candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                environment = candidate;
                return true;
            }
        }

        environment = default;
        return false;
    }
}
