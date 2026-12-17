using System.Text.Json.Serialization;

namespace Wlcm;

/// <summary>A WLCM payment provider. Open set: a value WLCM adds later still deserializes.</summary>
/// <param name="Value">The provider code as WLCM sends it.</param>
[JsonConverter(typeof(WlcmStringValueConverter<WlcmProvider>))]
public readonly record struct WlcmProvider(string Value) : IWlcmStringValue<WlcmProvider>
{
    /// <summary>Click.</summary>
    public static WlcmProvider Click { get; } = new("click");

    /// <summary>Paylov.</summary>
    public static WlcmProvider Paylov { get; } = new("paylov");

    /// <summary>Payme.</summary>
    public static WlcmProvider Payme { get; } = new("payme");

    /// <summary>Uzum.</summary>
    public static WlcmProvider Uzum { get; } = new("uzum");

    /// <summary>UzQR.</summary>
    public static WlcmProvider UzQr { get; } = new("uzqr");

    /// <summary>Alif.</summary>
    public static WlcmProvider Alif { get; } = new("alif");

    static WlcmProvider IWlcmStringValue<WlcmProvider>.From(string value) => new(value);

    /// <inheritdoc />
    public override string ToString() => Value;
}
