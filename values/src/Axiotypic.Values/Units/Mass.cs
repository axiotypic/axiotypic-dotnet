// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values.Units;

/// <summary>
/// Represents a mass quantity, stored internally in grams.
/// </summary>
/// <remarks>
/// Conversion uses <see cref="double"/>, so a value in another unit can change in its last digit. Use
/// <see cref="DecimalQuantity"/> where decimal precision matters.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonStringMassConverter))]
public readonly record struct Mass : IQuantity<double, UnitOfMass>, IComparable<Mass>, IRepeatableHash64
{
    private Mass(double valueInGrams)
    {
        Amount = valueInGrams == 0d ? 0d : valueInGrams;
    }

    /// <summary>
    /// Gets the amount of the quantity.
    /// </summary>
    public double Amount { get; }

    /// <summary>
    /// Gets the units of the amount of the quantity.
    /// </summary>
    public UnitOfMass Units => UnitOfMass.Gram;

    /// <summary>
    /// Returns the amount of this mass in the given <paramref name="unit"/>. The result is a number, not a
    /// <see cref="Mass"/>. It is infinite if it exceeds the range of a <see cref="double"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    public double GetValueIn(UnitOfMass unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return unit == UnitOfMass.Gram ? Amount : Amount / unit.BaseUnits;
    }

    /// <summary>
    /// Returns the mass expressed in the given <paramref name="unitOfMass"/>, as <see cref="GetValueIn"/> does.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfMass"/> is <see langword="null"/>.</exception>
    public double ConvertValueTo(UnitOfMass unitOfMass)
    {
        ArgumentNullException.ThrowIfNull(unitOfMass);

        return GetValueIn(unitOfMass);
    }

    /// <summary>
    /// Gets the mass in grams.
    /// </summary>
    public double Grams => Amount;

    /// <summary>
    /// Gets the mass in kilograms.
    /// </summary>
    public double Kilograms => GetValueIn(UnitOfMass.Kilogram);

    /// <summary>
    /// A <see cref="Mass"/> of zero grams.
    /// </summary>
    public static readonly Mass Zero;

    /// <summary>
    /// Creates a <see cref="Mass"/> from a value in grams.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite.</exception>
    public static Mass FromGrams(double g)
    {
        return new Mass(QuantityAmount.ToBaseUnits(g, 1));
    }

    /// <summary>
    /// Creates a <see cref="Mass"/> from a value in kilograms.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in grams.</exception>
    public static Mass FromKilograms(double kg)
    {
        return new Mass(QuantityAmount.ToBaseUnits(kg, UnitOfMass.Kilogram.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Mass"/> from a value in milligrams.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in grams.</exception>
    public static Mass FromMilligrams(double mg)
    {
        return new Mass(QuantityAmount.ToBaseUnits(mg, UnitOfMass.Milligram.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Mass"/> from a value in ounces.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in grams.</exception>
    public static Mass FromOunces(double oz)
    {
        return new Mass(QuantityAmount.ToBaseUnits(oz, UnitOfMass.Ounce.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Mass"/> from a value in pounds.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in grams.</exception>
    public static Mass FromPounds(double lb)
    {
        return new Mass(QuantityAmount.ToBaseUnits(lb, UnitOfMass.Pound.BaseUnits));
    }

    /// <summary>
    /// Creates a <see cref="Mass"/> from an amount in the given <paramref name="unit"/>. The unit can be a custom
    /// one, because only the number of grams is kept.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unit"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The amount is not finite in grams.</exception>
    public static Mass From(double amount, UnitOfMass unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return new Mass(QuantityAmount.ToBaseUnits(amount, unit.BaseUnits));
    }

    /// <summary>
    /// Parses a string of the form "&lt;amount&gt;&lt;unit-abbreviation&gt;" (for
    /// example, "2.5kg" or "2.5 kg") into a <see cref="Mass"/> using the current culture.
    /// </summary>
    /// <exception cref="FormatException">The value could not be parsed.</exception>
    /// <inheritdoc cref="TryParse(string?, out Mass)" path="/remarks"/>
    public static Mass Parse(string? value)
    {
        if (TryParse(value, out var mass))
        {
            return mass;
        }

        throw new FormatException("Invalid mass value.");
    }

    /// <summary>
    /// Attempts to parse a string of the form "&lt;amount&gt;&lt;unit-abbreviation&gt;"
    /// into a <see cref="Mass"/> using <see cref="NumberStyles.Float"/> combined with
    /// <see cref="NumberStyles.AllowThousands"/> and the current culture.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// Digits can be grouped only where the culture groups them. In en-US, "1,250.5 kg" is read, and "2,5 kg" is refused
    /// because it probably has a decimal comma. "2,500 kg" is read as 2500, even if the writer meant 2.5, so give the
    /// culture of the person who wrote the text.
    /// </remarks>
    public static bool TryParse([NotNullWhen(true)] string? value, out Mass mass)
    {
        return TryParse(value, QuantityText.DisplayStyle, null, out mass);
    }

    /// <summary>
    /// Attempts to parse a string of the form "&lt;amount&gt;&lt;unit-abbreviation&gt;"
    /// into a <see cref="Mass"/>, using the given number style and format provider for
    /// the numeric portion.
    /// </summary>
    /// <returns><see langword="true"/> if the value was parsed successfully; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// If <paramref name="style"/> includes <see cref="NumberStyles.AllowThousands"/>, as <see cref="NumberStyles.Number"/>
    /// does, digits can be grouped only where the culture groups them, with its separator for numbers and not the one for
    /// currency. In en-US, "1,250.5 kg" is then read, and "2,5 kg" is refused because it probably has a decimal comma.
    /// "2,500 kg" is read as 2500, even if the writer meant 2.5. To refuse every group separator, use
    /// <see cref="NumberStyles.Float"/>.
    /// <para>
    /// Avoid styles that allow a currency symbol, such as <see cref="NumberStyles.Any"/>. .NET then also accepts the
    /// decimal separator for currency. In en-NL, where that is a point and digits are grouped as in "1.250", it reads
    /// "1.250 kg" as 1.25. <see cref="NumberStyles.Float"/> with <see cref="NumberStyles.AllowThousands"/> reads 1250.
    /// </para>
    /// </remarks>
    public static bool TryParse([NotNullWhen(true)] string? value, NumberStyles style, IFormatProvider? formatProvider, out Mass mass)
    {
        var trimmed = value.AsSpan().Trim();
        var unitStart = trimmed.Length;

        while (unitStart > 0 && char.IsAsciiLetter(trimmed[unitStart - 1]))
        {
            unitStart--;
        }

        if (unitStart > 0 && unitStart < trimmed.Length
            && UnitOfMass.TryParse(trimmed[unitStart..], out var unitOfMass)
            && QuantityText.TryParseAmount(trimmed[..unitStart], style, formatProvider, out var amount))
        {
            var grams = amount * unitOfMass.BaseUnits;
            if (double.IsFinite(grams))
            {
                mass = new Mass(grams);
                return true;
            }
        }

        mass = default;
        return false;
    }

    /// <summary>
    /// Returns a string of the form "&lt;amount&gt;g" using the value in grams.
    /// </summary>
    public override string ToString()
    {
        return ToString(null, null, UnitOfMass.Gram);
    }

    /// <summary>
    /// Formats the mass in grams using the given format and format provider.
    /// </summary>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return ToString(format, formatProvider, UnitOfMass.Gram);
    }

    /// <summary>
    /// Formats the mass in the given <paramref name="unitOfMass"/> using the supplied
    /// format and format provider, appending the unit's abbreviation.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="unitOfMass"/> is <see langword="null"/>.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider, UnitOfMass unitOfMass)
    {
        ArgumentNullException.ThrowIfNull(unitOfMass);

        return GetValueIn(unitOfMass).ToString(format, formatProvider) + unitOfMass.Abbreviation;
    }

    /// <inheritdoc/>
    public int CompareTo(Mass other)
    {
        return Amount.CompareTo(other.Amount);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var h0 = RepeatableHash64Provider.Default.GetRepeatableHashCode(Amount);
        var h1 = Units.GetRepeatableHashCode();
        return RepeatableHash64Provider.Default.CombineHashCodes(h0, h1);
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than <paramref name="right"/>.</summary>
    public static bool operator <(Mass left, Mass right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
    public static bool operator <=(Mass left, Mass right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than <paramref name="right"/>.</summary>
    public static bool operator >(Mass left, Mass right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Indicates whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
    public static bool operator >=(Mass left, Mass right)
    {
        return left.CompareTo(right) >= 0;
    }
}
