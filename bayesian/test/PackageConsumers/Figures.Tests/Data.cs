// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Plot;

/// <summary>Compares the values in a figure with values from the public statistics.</summary>
internal static class Data
{
    /// <summary>Joins several lines as the figures do, with one missing point between them.</summary>
    internal static Layer Lines(IEnumerable<(double[] X, double[] Y)> lines)
    {
        var all = lines.ToArray();
        return Mark.Line(Join(all.Select(line => line.X)), Join(all.Select(line => line.Y)));

        static Column<double> Join(IEnumerable<double[]> parts) =>
            Column.Copy(parts.SelectMany(part => part.Append(double.NaN)).SkipLast(1).ToArray());
    }

    /// <summary>Requires one layer with this key in a panel, and the same values in it.</summary>
    internal static void MustEqual(Panel panel, string key, Layer expected)
    {
        var actual = panel.Layers.Single(layer => layer.Key == key);
        // Two layers are equal if they have the same marks, values and style. The style is not checked here.
        if (!Plain(expected.WithKey(key)).Equals(Plain(actual)))
        {
            throw new InvalidOperationException($"The layer '{key}' differs from the public statistics.");
        }
    }

    private static Layer Plain(Layer layer)
    {
        var plain = layer.WithTitle("Data").WithColor(new Rgba32(0, 0, 0, 255)).WithOpacity(1);
        // Points have a marker. Lines have a width and dashes.
        return layer.Key is "estimates" or "leading" or "divergences"
            ? plain.WithMarker(MarkerShape.Disc)
            : plain.WithLineWidth(2).WithDashes(LineDashes.Solid);
    }
}
