// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Plot;

public sealed partial class PreparedFigure
{
    private const int MostPlacesInText = 10;

    /// <summary>Gets the surface, or null for a figure with panels.</summary>
    internal PreparedSurface? Surface { get; init; }

    private static string DescribeSurface(PreparedSurface surface)
    {
        var grid = surface.Grid;
        var missing = grid.FindMissing().Length;
        var text = surface.IsEmpty ? "No cell has a value at each corner. " : "";
        text += $"{DescribeAxis(surface.X, "X")} {DescribeAxis(surface.Y, "Y")} {DescribeAxis(surface.Z, "Z")}";
        text += string.Create(
            CultureInfo.InvariantCulture,
            $" Surface over {grid.X.Values.Length} by {grid.Y.Values.Length} grid positions, {missing} missing. Seen at a turn of {surface.Turn:R}° and an elevation of {surface.Elevation:R}°.");
        if (grid.Lowest is not { } lowest || grid.Highest is not { } highest)
        {
            return text;
        }

        var (low, high) = WriteSignificant(grid.Values.Values[lowest], grid.Values.Values[highest]);
        return grid.Values.Values[lowest] == grid.Values.Values[highest]
            ? $"{text} Every value is {low}."
            : $"{text} Lowest value {low} at {DescribePlaces(surface, lowest)}. Highest value {high} at {DescribePlaces(surface, highest)}.";
    }

    /// <summary>Lists the positions with the same value as the first one, up to ten of them.</summary>
    private static string DescribePlaces(PreparedSurface surface, int first)
    {
        var values = surface.Grid.Values.Values;
        var places = new List<string>();
        var more = 0;
        for (var i = first; i < values.Length; i++)
        {
            if (values[i] != values[first])
            {
                continue;
            }

            if (places.Count < MostPlacesInText)
            {
                places.Add(surface.Describe(i));
            }
            else
            {
                more++;
            }
        }

        // The name of a position can contain a comma or an "and".
        return string.Join("; ", places) + (more == 0 ? "" : $"; and {Count(more, "more position")}");
    }

    /// <summary>Writes two numbers with four significant digits, or with more if they differ and would look the same.</summary>
    private static (string First, string Second) WriteSignificant(double first, double second)
    {
        // 17 digits tell any two doubles apart.
        var digits = 4;
        while (digits < 17 && first != second && Write(first, digits) == Write(second, digits))
        {
            digits++;
        }

        return (Write(first, digits), Write(second, digits));

        // The same as the format "G", but with the zeros at the end.
        static string Write(double value, int digits)
        {
            if (value == 0)
            {
                return "0";
            }

            var text = value.ToString(string.Create(CultureInfo.InvariantCulture, $"E{digits - 1}"), CultureInfo.InvariantCulture);
            var end = text.IndexOf('E', StringComparison.Ordinal);
            var exponent = int.Parse(text.AsSpan(end + 1), CultureInfo.InvariantCulture);
            return exponent > -5 && exponent < digits
                ? value.ToString(string.Create(CultureInfo.InvariantCulture, $"F{digits - 1 - exponent}"), CultureInfo.InvariantCulture)
                : string.Create(CultureInfo.InvariantCulture, $"{text[..end]}E{(exponent < 0 ? '-' : '+')}{Math.Abs(exponent):00}");
        }
    }
}
