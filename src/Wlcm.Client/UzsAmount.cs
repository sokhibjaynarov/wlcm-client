using System.Globalization;

namespace Wlcm;

/// <summary>
/// A non-negative amount of Uzbek so'm. Stored internally as whole tiyin (1 so'm = 100 tiyin),
/// so no floating point is ever involved.
/// </summary>
public readonly record struct UzsAmount : IComparable<UzsAmount>
{
    private const long TiyinPerSom = 100;

    private UzsAmount(long tiyin) => Tiyin = tiyin;

    /// <summary>The amount in tiyin.</summary>
    public long Tiyin { get; }

    /// <summary>The amount in so'm (may carry up to two decimal places).</summary>
    public decimal Som => Tiyin / (decimal)TiyinPerSom;

    /// <summary>True when the amount has no tiyin part.</summary>
    public bool IsWholeSom => Tiyin % TiyinPerSom == 0;

    /// <summary>The amount in whole so'm; throws <see cref="InvalidOperationException"/> when a tiyin part exists.</summary>
    public long WholeSom => IsWholeSom
        ? Tiyin / TiyinPerSom
        : throw new InvalidOperationException("The amount has a tiyin part and is not a whole number of so'm.");

    /// <summary>Creates an amount from tiyin.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="tiyin"/> is negative.</exception>
    public static UzsAmount FromTiyin(long tiyin)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tiyin);
        return new UzsAmount(tiyin);
    }

    /// <summary>Creates an amount from whole so'm.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="som"/> is negative.</exception>
    /// <exception cref="OverflowException">The amount in tiyin does not fit a <see cref="long"/>.</exception>
    public static UzsAmount FromSom(long som)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(som);
        return new UzsAmount(checked(som * TiyinPerSom));
    }

    /// <summary>Creates an amount from so'm with at most two decimal places.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="som"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="som"/> has more than two decimal places.</exception>
    /// <exception cref="OverflowException">The amount in tiyin does not fit a <see cref="long"/>.</exception>
    public static UzsAmount FromSom(decimal som)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(som);
        var tiyin = checked(som * TiyinPerSom);
        if (decimal.Truncate(tiyin) != tiyin)
        {
            throw new ArgumentException("The amount has more than two decimal places (a fractional tiyin).", nameof(som));
        }

        return new UzsAmount(checked((long)tiyin));
    }

    /// <inheritdoc />
    public int CompareTo(UzsAmount other) => Tiyin.CompareTo(other.Tiyin);

    /// <summary>Formats as <c>1234.50 UZS</c> (invariant culture).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Tiyin / TiyinPerSom}.{Tiyin % TiyinPerSom:00} UZS");
}
