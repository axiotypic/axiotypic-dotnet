#!/usr/bin/env -S dotnet --
#:include ColorMath.cs
#:include ColorScales.cs
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Writes the stops of the default color scales for ColorLevels.cs, and measures them against the limits in Color-scales.md.
// Run it from the repository root with dotnet run --file plot/eng/ColorStops.cs --

using Axiotypic.Engineering;

foreach (var hasMiddle in new[] { false, true })
{
    foreach (var dark in new[] { false, true })
    {
        var stops = hasMiddle ? ColorScales.AroundMiddle(dark) : ColorScales.LowToHigh(dark);
        var measures = ColorScaleMeasures.Measure(stops, dark ? ColorScales.DarkPage : ColorScales.LightPage, hasMiddle);
        var (kind, page) = (hasMiddle ? "Around a middle" : "Low to high", dark ? "dark" : "light");
        Console.WriteLine(FormattableString.Invariant($"{kind}, {page} page"));
        Console.WriteLine(string.Join(", ", stops.Select(color => $"0x{color:x6}")));
        Console.WriteLine(FormattableString.Invariant(
            $"Steps of lightness within {measures.UnevenStep:P1} of the average, limit {ColorScaleMeasures.MaxUnevenStep:P0}"));
        foreach (var vision in Enum.GetValues<Vision>())
        {
            Console.WriteLine(FormattableString.Invariant(
                $"Smallest step, {vision}: {measures.Neighbors[(int)vision]:F2}, limit {ColorScaleMeasures.MinNeighbors:F1}"));
        }

        Console.WriteLine(FormattableString.Invariant($"Contrast with the page: {measures.Contrast:F2}, limit {ColorScaleMeasures.MinContrast:F1}"));
        if (hasMiddle)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"Lightness of the two sides within {measures.Mirror:F2}, limit {ColorScaleMeasures.MaxMirror:F0}"));
            Console.WriteLine(FormattableString.Invariant(
                $"Smallest difference between the sides: {measures.Sides:F1}, limit {ColorScaleMeasures.MinSides:F0}"));
        }

        Console.WriteLine();
    }
}
