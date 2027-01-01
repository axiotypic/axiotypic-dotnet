// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>Checks the levels of the caller, or chooses some.</summary>
internal static class ContourLevels
{
    // This gives from four to eight levels, unless the values are so close together that doubles cannot separate the levels.
    private const int MaxIntervals = 8;

    // A longer label would need a wide gap in its line. It is often the result of a division or a rounding error.
    private const int MaxLabelLength = 10;

    /// <summary>Copies levels. There can be none.</summary>
    /// <exception cref="ArgumentException">A level is not finite, or the levels do not increase.</exception>
    public static ImmutableArray<double> Copy(ReadOnlySpan<double> levels)
    {
        for (var i = 0; i < levels.Length; i++)
        {
            if (!double.IsFinite(levels[i]) || (i > 0 && levels[i] <= levels[i - 1]))
            {
                throw new ArgumentException($"Give finite levels in strictly increasing order. Check level {i}.", nameof(levels));
            }
        }

        return [.. levels];
    }

    /// <summary>Chooses round levels between the lowest and the highest value, as for the ticks of a linear axis.</summary>
    /// <remarks>
    /// It leaves out the lowest and the highest value themselves, where there is no line to draw or only part of one. Equal values
    /// and missing ones give no levels.
    /// </remarks>
    public static ImmutableArray<double> Choose(ContourGrid grid)
    {
        if (grid.Lowest is not { } lowest || grid.Highest is not { } highest)
        {
            return [];
        }

        var (low, high) = (grid.Values.Values[lowest], grid.Values.Values[highest]);
        if (low == high)
        {
            return [];
        }

        // Rounding can move a level onto its neighbor or onto one of the two values.
        var ticks = Ticks.Choose(new(ExactNumber.FromDouble(low), ExactNumber.FromDouble(high)), MaxIntervals);
        return [.. ticks.Select(tick => tick.Value.ToDouble()).Where(level => level > low && level < high).Distinct()];
    }

    /// <summary>Writes each level for the label of its line, in the style of the ticks.</summary>
    /// <remarks>
    /// A label of more than ten characters is rounded to four digits, or to more if two levels would look the same. The table and the
    /// summary keep the level itself.
    /// </remarks>
    public static ImmutableArray<string> Write(ImmutableArray<double> levels)
    {
        var exact = levels.Select(level => Write(level.ToString("R", CultureInfo.InvariantCulture))).ToArray();
        for (var digits = 4; ; digits++)
        {
            // 17 digits tell any two doubles apart.
            var format = string.Create(CultureInfo.InvariantCulture, $"G{digits}");
            ImmutableArray<string> labels =
                [.. exact.Select((label, i) => label.Length <= MaxLabelLength ? label : Write(levels[i].ToString(format, CultureInfo.InvariantCulture)))];
            if (digits == 17 || labels.Distinct(StringComparer.Ordinal).Count() == labels.Length)
            {
                return labels;
            }
        }

        // Changes 1E-05 and 0.00001 to the same text, which is the one that an axis would have.
        static string Write(string number)
        {
            var parts = number.Split('E');
            var point = parts[0].IndexOf('.', StringComparison.Ordinal);
            var decimals = point < 0 ? 0 : parts[0].Length - point - 1;
            var digits = BigInteger.Parse(parts[0].Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
            var exponent = parts.Length == 1 ? 0 : int.Parse(parts[1], CultureInfo.InvariantCulture);
            return Ticks.Format([digits], exponent - decimals)[0];
        }
    }
}
