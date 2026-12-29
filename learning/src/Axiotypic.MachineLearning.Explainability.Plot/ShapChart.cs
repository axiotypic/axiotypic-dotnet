// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>A labeled figure with a default page that fits the input names.</summary>
public abstract class ShapChart : IContentSource
{
    private readonly string _title;
    private readonly string _axis;
    private readonly string[] _labels;

    private protected ShapChart(Panel panel, string title, string axis, string[] labels)
    {
        _title = Label(title);
        _axis = axis;
        _labels = labels;
        var labeled = panel.WithY(Axis.Category().Reverse());
        Figure = Figure.Single(labeled).WithTitle(_title)
            .WithDescription($"{axis}. {string.Join("; ", labels)}.");
    }

    /// <summary>The native Plot figure for custom layout or inspection.</summary>
    public Figure Figure { get; }

    /// <summary>Draws the figure with the default Plot fonts and invariant number formatting.</summary>
    public PlotLayout Layout()
    {
        // Measuring here keeps the default fonts out of a trimmed program that only prints the chart.
        var style = Figure.DefaultTextStyle(14);
        // Plot centers the title over the data area. Leave the full label margin to its left.
        var margin = _labels.Max(Measure) + 100;
        var dataWidth = Math.Max(480, Math.Max(Measure(_title), Measure(_axis)));
        var size = new SizeD(Math.Max(760, margin + dataWidth), 120 + _labels.Length * 48d);
        return Figure.Layout(size, style, CultureInfo.InvariantCulture);

        double Measure(string label) => TextLayout.SingleLine(label, style).Advance;
    }

    /// <summary>Describes the figure and its tables with an SVG sized to fit the input names.</summary>
    /// <remarks>Only a writer that requests the image calls <see cref="Layout"/>.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        var image = (ImageBlock)Figure.ToContent(options).Blocks.Single();
        return RichContent.Create(new ImageBlock(image.Description, ImageSource.Svg(stream => Layout().WriteSvg(stream)))
        {
            Title = image.Title,
            Data = image.Data,
        });
    }

    /// <summary>Writes the figure's title and description as invariant text without laying it out.</summary>
    public override string ToString() => Figure.ToString();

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

    // Plot needs single-line labels. Keep a literal "\n" distinct from a line break, since a label is also a category.
    private protected static string Label(string value)
    {
        var label = value.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("\uFFFE", @"\uFFFE", StringComparison.Ordinal)
            .Replace("\uFFFF", @"\uFFFF", StringComparison.Ordinal);
        // Render a block directly so that a trimmed program can discard the image writers.
        return new ParagraphBlock(label).ToString().TrimEnd('\n');
    }
}
