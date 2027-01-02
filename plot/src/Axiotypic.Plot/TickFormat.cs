// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;

namespace Axiotypic.Plot;

/// <summary>
/// Says how an axis writes the numbers or dates beside its ticks, or a heat map the numbers in its cells. A format never changes, and
/// threads can share one.
/// </summary>
/// <remarks>
/// <para>
/// Give one to <see cref="Axis.WithTickFormat"/> or <see cref="Layer.WithCellLabels"/>. The layout culture supplies the signs, the
/// decimal separator, the place of the percent sign and the names of months. Tables, summaries and positions keep the original values.
/// </para>
/// <para>
/// <see cref="Fixed"/> and <see cref="Percent"/> are for numbers. <see cref="Year"/>, <see cref="MonthAndYear"/>,
/// <see cref="Date"/>, <see cref="Time"/> and <see cref="DateAndTime"/> are for a UTC axis, and always write UTC.
/// </para>
/// <para>Two formats are equal when they are of the same kind and have the same number of decimal places.</para>
/// </remarks>
public sealed partial class TickFormat
{
    // Where the culture puts the sign and the percent symbol, in the order that NumberFormatInfo numbers them.
    private static readonly string[] _positivePercent = ["n %", "n%", "%n", "% n"];

    private static readonly string[] _negativePercent =
        ["-n %", "-n%", "-%n", "%-n", "%n-", "n-%", "n%-", "-% n", "n %-", "% n-", "% -n", "n- %"];

    private const int MostDecimals = 28;

    private readonly bool _percent;
    private readonly int _decimals;
    private readonly ExactNumber _scale;

    private TickFormat(bool percent, int decimals)
    {
        _percent = percent;
        _decimals = decimals;
        _scale = ExactNumber.PowerOfTen(decimals + (percent ? 2 : 0));
    }

    /// <summary>Gets the format of an axis that has no other. It writes as many digits, or as much of the date and time, as the ticks need.</summary>
    public static TickFormat Automatic { get; } = new(percent: false, -1);

    /// <summary>Makes a format with this number of decimal places. With two, 0.5 reads 0.50.</summary>
    /// <remarks>It has no exponent and no separator between thousands.</remarks>
    /// <param name="decimals">The number of decimal places, from 0 to 28.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> is negative or above 28.</exception>
    public static TickFormat Fixed(int decimals) => new(percent: false, Check(decimals));

    /// <summary>Makes a format that writes a share as a percentage. With no decimal places, 0.25 reads 25% or 25 %.</summary>
    /// <remarks>
    /// The culture decides whether a space comes before the sign. The invariant culture, which is the default, has one.
    /// There is no separator between thousands.
    /// </remarks>
    /// <param name="decimals">The number of decimal places of the percentage, from 0 to 28.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> is negative or above 28.</exception>
    public static TickFormat Percent(int decimals) => new(percent: true, Check(decimals));

    /// <summary>Says whether another format is of the same kind and has the same number of decimal places.</summary>
    public override bool Equals(object? obj) =>
        obj is TickFormat other && _percent == other._percent && _decimals == other._decimals && _calendar == other._calendar;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_percent, _decimals, _calendar);

    /// <summary>Writes numbers that stand side by side.</summary>
    /// <remarks>
    /// The automatic format gives them as many decimal places as they need, but no more than show three digits of the number furthest
    /// from zero. Calculated numbers would otherwise be too long to read. Numbers that need more places than a fixed format can have
    /// get an exponent, as they do beside a color bar.
    /// </remarks>
    internal string[] WriteCells(IReadOnlyList<ExactNumber> values, CultureInfo culture)
    {
        if (_decimals >= 0)
        {
            return Write(values, culture);
        }

        var largest = ExactNumber.FromInteger(0);
        foreach (var value in values)
        {
            var distance = value.Sign < 0 ? ExactNumber.FromInteger(0) - value : value;
            largest = distance.CompareTo(largest) > 0 ? distance : largest;
        }

        // With fewer places than this, the largest number would lose its first digit.
        var decimals = largest.IsZero ? 0 : Math.Max(0, -largest.FloorLog10());
        var most = largest.IsZero ? 0 : Math.Max(0, 2 - largest.FloorLog10());
        while (decimals < most && !values.All(new TickFormat(percent: false, decimals).IsExact))
        {
            decimals++;
        }

        if (decimals <= MostDecimals)
        {
            return Fixed(decimals).Write(values, culture);
        }

        var scale = ExactNumber.PowerOfTen(decimals);
        var labels = Ticks.Format([.. values.Select(value => Round(value * scale))], -decimals);
        return WriteLocal(culture, format => [.. labels.Select(label => Localize(label, format))]);

        static string Localize(string label, NumberFormatInfo format) => string.Concat(label.Select(c => c switch
        {
            '-' => format.NegativeSign,
            '.' => format.NumberDecimalSeparator,
            _ => c.ToString(),
        }));
    }

    /// <summary>Says whether the format can write a number without rounding it, or an instant without cutting it short.</summary>
    internal bool IsExact(ExactNumber value) => _calendar is { } calendar ? IsExact(calendar, value) : (value * _scale).IsInteger;

    /// <summary>Writes the numbers of one axis. If the culture could mislead a reader, all of them are invariant.</summary>
    internal string[] Write(IReadOnlyList<ExactNumber> values, CultureInfo culture) =>
        WriteLocal(culture, format => [.. values.Select(value => Write(value, format))]);

    private string[] WriteLocal(CultureInfo culture, Func<NumberFormatInfo, string[]> writeAll)
    {
        var numbers = culture.NumberFormat;
        if (numbers == NumberFormatInfo.InvariantInfo || string.IsNullOrWhiteSpace(numbers.NegativeSign)
            || (_percent && string.IsNullOrWhiteSpace(numbers.PercentSymbol)))
        {
            return writeAll(NumberFormatInfo.InvariantInfo);
        }

        // Only a collision needs a second pass. Keep local labels when rounding alone explains it.
        var localized = writeAll(numbers);
        var distinct = Count(localized);
        if (distinct == localized.Length)
        {
            return localized;
        }

        var invariant = writeAll(NumberFormatInfo.InvariantInfo);
        return distinct < Count(invariant) ? invariant : localized;

        static int Count(string[] labels) => labels.Distinct(StringComparer.Ordinal).Count();
    }

    private string Write(ExactNumber value, NumberFormatInfo format)
    {
        // Round in units of the last decimal place.
        var number = BigInteger.Abs(Round(value * _scale));
        var digits = number.ToString(CultureInfo.InvariantCulture).PadLeft(_decimals + 1, '0');
        if (_decimals > 0)
        {
            digits = digits[..^_decimals]
                + (_percent ? format.PercentDecimalSeparator : format.NumberDecimalSeparator)
                + digits[^_decimals..];
        }

        // A negative number that rounds to zero has no sign, so that it reads the same as zero.
        var negative = value.Sign < 0 && !number.IsZero;
        var pattern = !_percent ? (negative ? "-n" : "n")
            : negative ? _negativePercent[format.PercentNegativePattern]
            : _positivePercent[format.PercentPositivePattern];
        var result = new StringBuilder();
        foreach (var c in pattern)
        {
            result.Append(c switch
            {
                'n' => digits,
                '-' => format.NegativeSign,
                '%' => format.PercentSymbol,
                _ => " ",
            });
        }

        return result.ToString();
    }

    /// <summary>Rounds to a whole number, with halves away from zero.</summary>
    private static BigInteger Round(ExactNumber value)
    {
        var distance = value.Sign < 0 ? ExactNumber.FromInteger(0) - value : value;
        var number = (distance + ExactNumber.FromDecimal(0.5m)).Floor();
        return value.Sign < 0 ? -number : number;
    }

    private static int Check(int decimals)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(decimals, MostDecimals);
        return decimals;
    }
}
