// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Learning.Explainability.Plot;

/// <summary>A labeled figure with a default page that fits the input names.</summary>
public abstract class ShapChart
{
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 14);
    private readonly SizeD _size;

    private protected ShapChart(Panel panel, string title, string axis, string[] labels)
    {
        var labeled = panel.WithY(Axis.Category().Reverse());
        Figure = Figure.Single(labeled).WithTitle(title)
            .WithDescription($"{axis}. {string.Join("; ", labels)}.");
        // Plot centers the title over the data area. Leave the full label margin to its left.
        var margin = labels.Max(Measure) + 100;
        var dataWidth = Math.Max(480, Math.Max(Measure(title), Measure(axis)));
        _size = new(Math.Max(760, margin + dataWidth), 120 + labels.Length * 48d);
    }

    /// <summary>The native Plot figure for custom layout or inspection.</summary>
    public Figure Figure { get; }

    /// <summary>Draws the figure with the bundled DejaVu Sans face and invariant number formatting.</summary>
    public PlotLayout Layout() => Figure.Layout(_size, _style, CultureInfo.InvariantCulture);

    private protected static Axis Horizontal(double min, double max, string title)
    {
        var padding = min == max ? Math.Max(1, Math.Abs(min) * 0.05) : max * 0.06 - min * 0.06;
        var left = Math.Max(-double.MaxValue, min - padding);
        var right = Math.Min(double.MaxValue, max + padding);
        return Axis.Linear(new Range<double>(left, right)).WithTitle(title);
    }

    private protected static string Format(double value, bool signed = false)
    {
        if (value != 0 && Math.Abs(value) is < 0.005 or >= 1e7)
        {
            return (signed && value > 0 ? "+" : "") + value.ToString("G3", CultureInfo.InvariantCulture);
        }

        return value.ToString(signed ? "+0.00;-0.00;0.00" : "0.00", CultureInfo.InvariantCulture);
    }

    private static double Measure(string label) => TextLayout.SingleLine(label, _style).Advance;
}
