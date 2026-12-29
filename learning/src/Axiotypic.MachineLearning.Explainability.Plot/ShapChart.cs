// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>Drawing and reporting options shared by <see cref="ShapWaterfall"/> and <see cref="ShapDistribution"/>.</summary>
/// <remarks>
/// Use <see cref="Layout"/> to draw the chart, <see cref="ToString"/> for a plain text description
/// or a content writer to include the chart in a report. Labels are formatted for display. Read the
/// steps or series on the chart for the values before label rounding.
/// </remarks>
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

    /// <summary>The underlying Plot figure for inspecting layers or choosing a page size and text style.</summary>
    /// <remarks>Use the chart's <see cref="Layout"/> to size the page automatically for its labels.</remarks>
    public Figure Figure { get; }

    /// <summary>Measures the labels and draws the chart with the default Plot fonts and invariant number formatting.</summary>
    /// <returns>A layout sized for the title, axis and labeled rows. Reuse it to write the same chart several times.</returns>
    /// <remarks>
    /// For example, <c>chart.Layout().WriteSvg(stream)</c> writes an SVG and leaves the stream open.
    /// The page grows wider for long labels and taller as the number of rows increases.
    /// </remarks>
    /// <exception cref="PlotException">The figure cannot be prepared or the labels do not fit.</exception>
    /// <exception cref="OverflowException">A drawing coordinate exceeds the range of a double.</exception>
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

    /// <summary>Prepares the chart for a report, including the tables behind its layers.</summary>
    /// <param name="options">Culture and display limits for the tables. The row limit applies to each table.</param>
    /// <returns>One image block with the title, description, data tables and a source for the SVG.</returns>
    /// <remarks>
    /// Only a writer that requests the image calls <see cref="Layout"/>. For example,
    /// <c>HtmlContentWriter.Render(chart)</c> includes the image. Plain text uses the title and description.
    /// Limiting the table rows leaves all the marks in the chart.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="PlotException">The figure cannot be prepared.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        var image = (ImageBlock)Figure.ToContent(options).Blocks.Single();
        return RichContent.Create(new ImageBlock(image.Description, ImageSource.Svg(stream => Layout().WriteSvg(stream)))
        {
            Title = image.Title,
            Data = image.Data,
        });
    }

    /// <summary>Describes the chart in plain text without laying it out.</summary>
    /// <returns>The title and description, or the title and any problems found while preparing the figure.</returns>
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
