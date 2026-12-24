// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>How the labels of a figure write their numbers.</summary>
internal sealed class LabelCulture
{
    private LabelCulture(CultureInfo culture)
    {
        // A caller can change a culture later. ReadOnly alone is not enough: for a neutral culture, such as "fr", its result
        // shares the number format of the original. Clone copies the format too.
        Culture = CultureInfo.ReadOnly((CultureInfo)culture.Clone());
    }

    /// <summary>Gets the culture that a figure has until the caller gives another. It is the same on every machine.</summary>
    public static LabelCulture Invariant { get; } = new(CultureInfo.InvariantCulture);

    /// <summary>Gets the culture, which nothing can change.</summary>
    public CultureInfo Culture { get; }

    public static LabelCulture Create(CultureInfo culture)
    {
        return new(culture);
    }

    /// <summary>Writes the labels of some ticks with the decimal separator and the minus sign of the culture.</summary>
    /// <remarks>
    /// The digits stay 0 to 9 and thousands are not grouped, as when .NET writes a number with no format. .NET does not use
    /// <see cref="NumberFormatInfo.DigitSubstitution"/> either.
    /// </remarks>
    /// <param name="ticks">Ticks with a period and a hyphen in their labels, from <see cref="Ticks"/>.</param>
    public ImmutableArray<Tick> Write(ImmutableArray<Tick> ticks)
    {
        var format = Culture.NumberFormat;
        return format is { NumberDecimalSeparator: ".", NegativeSign: "-" }
            ? ticks
            : ImmutableArray.CreateRange(ticks, tick => tick with { Label = Write(tick.Label, format) });
    }

    /// <summary>Says whether two cultures have the same name and write numbers alike.</summary>
    public override bool Equals(object? obj)
    {
        return obj is LabelCulture other && Key.Equals(other.Key);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return Key.GetHashCode();
    }

    // A caller can change these in a culture and keep its name.
    private (string Name, string Separator, string Minus, string Plus) Key =>
        (Culture.Name, Culture.NumberFormat.NumberDecimalSeparator, Culture.NumberFormat.NegativeSign, Culture.NumberFormat.PositiveSign);

    private static string Write(string label, NumberFormatInfo format)
    {
        // One pass, because one sign of a culture can contain the other character.
        return string.Concat(label.Select(character => character switch
        {
            '.' => format.NumberDecimalSeparator,
            '-' => format.NegativeSign,
            _ => character.ToString(),
        }));
    }
}
