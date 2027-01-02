// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using TextLayout = Axiotypic.Typography.TextLayout;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>Drawing and reporting options shared by <see cref="ShapWaterfall"/> and <see cref="ShapDistribution"/>.</summary>
/// <remarks>
/// Use <see cref="Layout"/> to draw the chart, <see cref="ToString"/> for a plain text description
/// or a content writer to include the chart in a report. Labels are formatted for display and show
/// probabilities as percentages. Read the steps or series on the chart for the values of the
/// explanation, without conversion or rounding. Both keep the original input names. The chart
/// escapes line breaks and backslashes in labels so each fits on a single line.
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
    /// <remarks>The figure has a fixed default page size. Use the chart's <see cref="Layout"/> to
    /// measure its labels and allow extra room for long names or many inputs.
    /// <para>
    /// The positions and tables of the figure match its drawn axis. For probabilities they are percentages
    /// and percentage points, 100 times the values on the chart. A prediction of 0.55 is at 55.
    /// To calculate with the probabilities, use the steps or series of the chart.
    /// </para>
    /// </remarks>
    public Figure Figure { get; }

    /// <summary>Measures the labels and draws the chart with the default Plot fonts and invariant number formatting.</summary>
    /// <returns>A layout sized for the title, axis and labeled rows. Reuse it to write the same chart several times.</returns>
    /// <remarks>
    /// <c>layout.WriteSvg(stream)</c> writes the drawing, including the text outlines, and leaves
    /// the stream open. When embedding multiple SVGs inline on one page, give each one a different
    /// identifier prefix, for example <c>layout.WriteSvg(stream, "age-")</c>.
    /// </remarks>
    /// <example>
    /// Explain the probability of class 1 and save the first query's waterfall. The chart
    /// labels the reference mean and prediction as percentages and the change in percentage
    /// points. Creating the file replaces any previous file at this path.
    /// <code language="csharp">
    /// using System.IO;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    ///
    /// var training = Tensor.Create&lt;double&gt;([0, 1, 2, 3], [4, 1]);
    /// var query = Tensor.Create&lt;double&gt;([3], [1, 1]);
    /// var model = Classifiers.Logistic(penalty: 1).Fit(training, [0, 0, 1, 1]);
    /// var result = Shap.ExactBinary(model, training, query, ShapOutput.Probability);
    /// var plots = ShapPlot.FromDense(result, ["Practice sessions"], "Training rows");
    /// var chart = plots.CreateWaterfall(0);
    /// var layout = chart.Layout();
    /// using var file = File.Create("practice.svg");
    /// layout.WriteSvg(file);
    /// </code>
    /// </example>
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

    /// <summary>Describes the chart for a report, honoring any formatter for <see cref="Figure"/>.</summary>
    /// <param name="options">The formatters, the culture and the display limits for the tables. The row limit applies to each table.</param>
    /// <returns>
    /// The content from the formatter. Without one, an image block with the title, the description, the tables behind the
    /// layers and a source for the SVG.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Without a formatter, the chart waits until a writer requests the image to call <see cref="Layout"/>. For example,
    /// <c>HtmlContentWriter.Render(chart)</c> includes the image. Plain text uses the title and description.
    /// The <see cref="ImageBlock.Data"/> of a waterfall has tables of its bars. The points of a distribution have no table.
    /// <see cref="ContentOptions.MaxRows"/> limits each table separately and leaves every mark in
    /// the chart. To show fewer steps, set <c>maxInputs</c> when calling <see cref="ShapPlot.CreateWaterfall"/>.
    /// The tables use the units of the drawn axis, as <see cref="Figure"/> does. The HTML writer does not show them unless you
    /// write them yourself.
    /// </para>
    /// <para>
    /// A writer asks a formatter for <see cref="ShapChart"/> first, then one for <see cref="Figure"/>, whatever the order you add
    /// them in. A formatter for <see cref="Figure"/> can return any blocks. If it calls
    /// <see cref="ContentOptions.GetContent"/> with the same figure, that asks the other formatters that apply to the figure. If
    /// none of them replaces the content, the result is the image at the size of <see cref="Layout"/>.
    /// The members of the figure itself, such as <see cref="Axiotypic.Plot.Figure.ToContent"/>, keep its default page size. So does
    /// a changed copy, such as one from <see cref="Axiotypic.Plot.Figure.WithTitle"/>. That page can be too small for the labels,
    /// and the writer then throws a <see cref="PlotException"/>. To draw a chart another way, add a formatter for
    /// <see cref="ShapChart"/> and call <see cref="Layout"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="PlotException">The figure cannot be prepared.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.GetContent(Figure, Describe);
    }

    private RichContent Describe(ContentOptions options)
    {
        // The figure describes itself as one image. Only its default page size is wrong for the chart.
        var image = (ImageBlock)Figure.ToContent(options).Blocks.Single();
        return RichContent.Create(new ImageBlock(image.Description, ImageSource.Svg(stream => Layout().WriteSvg(stream)))
        {
            Title = image.Title,
            Data = image.Data,
        });
    }

    /// <summary>Describes the chart in plain text without laying it out.</summary>
    /// <returns>The title and description, or the title and any problems found while preparing the figure.</returns>
    /// <remarks>The description lists the axis and row labels. A distribution's labels give the mean
    /// magnitudes. For individual signed changes, read <see cref="ShapSeries.Values"/>.</remarks>
    public override string ToString() => Figure.ToString();

    /// <summary>Gets the factor from the scale of the explanation to the units of the drawn axis.</summary>
    private protected static double DrawnScale(bool probability) => probability ? 100 : 1;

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
