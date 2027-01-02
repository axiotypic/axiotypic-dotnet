// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing.Raster;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Plot;
using Axiotypic.Plot.Tests;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using Axiotypic.Typography;

namespace Axiotypic.MachineLearning.Explainability.Plot;

public sealed class ShapPlotTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The R comparisons allow 5e-13 for a mean and 1e-12 for a change. Allow 2e-12 for a level
    // formed by adding a change to the mean. The drawing shows 100 times these values.
    private const double Tolerance = 2e-12;
    private const double DrawnTolerance = 100 * Tolerance;

    // The log odds of a probability of 0.55. Those of 0.45 are the same with a minus sign.
    private static readonly double _logOdds = Math.Log(0.55 / 0.45);

    [Fact]
    public void BothChartsDescribeTheFigureAndWriteThePictureAtTheSizeThatFitsItsLabels()
    {
        var result = FormulaShap.Exact(Fit(), Training(), Rows([12, 8], ["B", "A"]),
            PredictionScale.Probability, cancellationToken: Token);
        var plots = ShapPlot.FromFormula(result, "Training rows");
        ShapChart[] charts = [plots.CreateWaterfall(0), plots.CreateDistribution()];
        foreach (var chart in charts)
        {
            Assert.Equal(chart.Figure.ToString(), chart.ToString());
            Assert.Equal(chart.ToString(), TextContentWriter.Render(chart));
            var image = Assert.IsType<ImageBlock>(Assert.Single(chart.ToContent(ContentOptions.Default).Blocks));
            var figure = Assert.IsType<ImageBlock>(Assert.Single(chart.Figure.ToContent(ContentOptions.Default).Blocks));
            Assert.Equal(figure.Data.Blocks.Length, image.Data.Blocks.Length);
            Assert.Contains("Training rows", image.Title, StringComparison.Ordinal);
            Assert.Contains("percentage points", image.Description, StringComparison.Ordinal);
            Assert.Contains("percentage points", MarkdownContentWriter.Render(chart), StringComparison.Ordinal);
            Assert.Contains("percentage points", HtmlContentWriter.Render(chart), StringComparison.Ordinal);
            using var expected = new MemoryStream();
            using var actual = new MemoryStream();
            chart.Layout().WriteSvg(expected);
            image.Source.WriteTo(actual);
            Assert.Equal(expected.ToArray(), actual.ToArray());
        }
    }

    [Fact]
    public void AFormatterForFigureReplacesTheContentOfBothCharts()
    {
        var text = RichContent.Create(new ParagraphBlock("Alternative"));
        var blocks = RichContent.Create(new ParagraphBlock("First"), new ParagraphBlock("Second"));
        foreach (var chart in LongCharts())
        {
            foreach (var custom in new[] { text, blocks, RichContent.Empty })
            {
                var options = new ContentOptions
                {
                    Formatters = ContentFormatters.Empty.With<Figure>((figure, _) => ReferenceEquals(figure, chart.Figure)
                        ? custom : throw new InvalidOperationException()),
                };
                Assert.Same(custom, chart.ToContent(options));
                Assert.Same(custom, options.GetContent(chart));
            }
        }
    }

    [Fact]
    public void AFormatterThatAddsACaptionKeepsTheSizeThatFitsTheLabels()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<Figure>((figure, inner) =>
                RichContent.Create([new ParagraphBlock("Caption"), .. inner.GetContent(figure).Blocks])),
        };
        foreach (var chart in LongCharts())
        {
            // The default page of a figure is too small for these labels.
            Assert.Throws<PlotException>(() => Svg(Image(chart.Figure.ToContent(ContentOptions.Default).Blocks)));

            var blocks = chart.ToContent(options).Blocks;
            Assert.Equal(2, blocks.Length);
            Assert.Equal("Caption\n", blocks[0].ToString());
            Assert.Equal(Svg(chart), Svg(Image(blocks[1..])));

            // A formatter that replaces the content comes before the image of the chart.
            var text = new ParagraphBlock("Alternative");
            var replaced = ContentFormatters.Empty.With<Figure>((_, _) => RichContent.Create(text))
                .With<Figure>((figure, inner) => inner.GetContent(figure));
            Assert.Same(text, Assert.Single(chart.ToContent(new() { Formatters = replaced }).Blocks));
        }
    }

    [Fact]
    public void AFormatterForTheChartComesBeforeOneForFigure()
    {
        var formatters = ContentFormatters.Empty
            .With<ShapChart>((chart, _) => chart.ToContent(ContentOptions.Default))
            .With<Figure>((_, _) => throw new InvalidOperationException());
        foreach (var chart in LongCharts())
        {
            var image = Image(new ContentOptions { Formatters = formatters }.GetContent(chart).Blocks);
            Assert.Equal(Svg(chart), Svg(image));
        }
    }

    [Fact]
    public void AFormatterThatDrawsTheFigureAnotherWayNeedsTheSizeOfTheChart()
    {
        // The formatter of the Content guide draws every figure at its default size.
        var figures = ContentFormatters.Empty.With<Figure>((figure, inner) =>
            Png(Image(figure.ToContent(inner).Blocks), () => figure.Layout()));
        var charts = figures.With<ShapChart>((chart, _) => Png(Image(chart.ToContent(ContentOptions.Default).Blocks), chart.Layout));
        var copies = ContentFormatters.Empty.With<Figure>((figure, inner) => inner.GetContent(figure.WithTitle("Figure 1")));
        var sized = copies.With<ShapChart>((chart, inner) => inner.GetContent(
            chart.Figure.WithTitle("Figure 1").Layout(chart.Layout().Picture.Size, Figure.DefaultTextStyle(14), CultureInfo.InvariantCulture)));
        foreach (var chart in LongCharts())
        {
            Assert.Throws<PlotException>(() => Write(figures));
            Assert.Throws<PlotException>(() => Write(copies));

            // A PNG file gives its width and height in the 8 bytes that start at byte 16.
            var size = chart.Layout().Picture.Size;
            var png = Write(charts);
            Assert.Equal(2 * size.Width, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), 1d);
            Assert.Equal(2 * size.Height, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)), 1d);

            var svg = XElement.Parse(Encoding.UTF8.GetString(Write(sized)));
            Assert.Equal("Figure 1", svg.Element(svg.Name.Namespace + "title")?.Value);
            Assert.Equal(XElement.Parse(Svg(chart)).Attribute("viewBox")?.Value, svg.Attribute("viewBox")?.Value);

            byte[] Write(ContentFormatters formatters)
            {
                using var stream = new MemoryStream();
                Image(new ContentOptions { Formatters = formatters }.GetContent(chart).Blocks).Source.WriteTo(stream);
                return stream.ToArray();
            }
        }

        static RichContent Png(ImageBlock image, Func<PlotLayout> layout) => RichContent.Create(
            new ImageBlock(image.Description, ImageSource.Png(stream => PngWriter.Write(layout().Picture, stream, scale: 2)))
            {
                Title = image.Title,
                Data = image.Data,
            });
    }

    [Fact]
    public void TheRowLimitShortensTheTablesOfAWaterfallAndKeepsEveryMark()
    {
        var chart = ShapPlot.FromDense(Sum(5, 4, 3, 2, 1), ["a", "b", "c", "d", "e"], "Controls").CreateWaterfall(0);
        var all = Image(chart.ToContent(new() { MaxRows = null }).Blocks);
        var limited = Image(chart.ToContent(new() { MaxRows = 2 }).Blocks);
        Assert.Equal(chart.ToString(), $"{limited.Title}\n{limited.Description}\n");

        // Every change is positive, so one table has all five bars.
        Assert.Equal(5, Assert.IsType<TableBlock>(Assert.Single(all.Data.Blocks)).Rows.Length);
        var table = Assert.IsType<TableBlock>(Assert.Single(limited.Data.Blocks));
        Assert.Equal(2, table.Rows.Length);
        Assert.Equal(3, table.Omitted!.Count);
        Assert.Equal(Svg(chart), Svg(limited));

        // The HTML writer shows a table only if the caller writes the data of the image.
        Assert.DoesNotContain("<table", HtmlContentWriter.Render(chart), StringComparison.Ordinal);
        Assert.Contains("<table", HtmlContentWriter.Render(limited.Data), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainTextDoesNotLayOutTheChart()
    {
        // The library cannot lay out hieroglyphs, so any attempt to draw these charts fails.
        var plots = ShapPlot.FromDense(Sum(2, 1), ["\U00013000", "b"], "Controls");
        foreach (var chart in new ShapChart[] { plots.CreateWaterfall(0), plots.CreateDistribution() })
        {
            Assert.Throws<TypographyException>(chart.Layout);
            Assert.Contains("\U00013000", TextContentWriter.Render(chart), StringComparison.Ordinal);
            Assert.Throws<TypographyException>(() => HtmlContentWriter.Render(chart));
        }
    }

    [Fact]
    public void BothChartsDrawSingleLineLabelsAndKeepTheOriginalInputNames()
    {
        const string Name = "x|y\n\u202Ez";
        var plots = ShapPlot.FromDense(Sum(2, 1), [Name, @"x|y\n\u202Ez"], "Controls\nA\uFFFE\uFFFF", "kg\nper row");
        var waterfall = plots.CreateWaterfall(0);
        var distribution = plots.CreateDistribution();
        Assert.Equal(Name, waterfall.Steps[0].Name);
        Assert.Equal(Name, distribution.Inputs[0].Name);
        ShapChart[] charts = [waterfall, distribution];
        foreach (var chart in charts)
        {
            Assert.Contains(@"x|y\n\u202Ez", chart.ToString(), StringComparison.Ordinal);
            Assert.Contains(@"x|y\\n\\u202Ez", chart.ToString(), StringComparison.Ordinal);
            Assert.Contains(@"Controls\nA\uFFFE\uFFFF", chart.ToString(), StringComparison.Ordinal);
            Assert.Contains(@"x\|y\\n\\u202Ez", MarkdownContentWriter.Render(chart), StringComparison.Ordinal);
            Assert.Contains(@"x|y\n\u202Ez", HtmlContentWriter.Render(chart), StringComparison.Ordinal);
            Assert.Contains(@"x|y\n\u202Ez", Svg(chart), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WaterfallKeepsUnroundedRMeansAndLabelsPercentagePoints()
    {
        var cases = ReferenceFile.Load("linear_models.json").GetProperty("cases");
        var p = ReferenceFile.Doubles(ReferenceFile.Find(cases, "binomial").GetProperty("fittedValues"));
        var empty = p.Average();
        var age = (p[2] + p[5] + p[8]) / 3;
        var group = (p[3] + p[4] + p[5]) / 3;
        var both = p[5];
        var first = ((age - empty) + (both - group)) / 2;
        var second = ((group - empty) + (both - age)) / 2;
        var queries = Rows([12, 8], ["B", "A"]);
        var result = FormulaShap.Exact(Fit(), Training(), queries, PredictionScale.Probability, cancellationToken: Token);
        var plots = ShapPlot.FromFormula(result, "Training rows");
        var waterfall = plots.CreateWaterfall(0);

        Assert.Equal(empty, waterfall.BaseValue, Tolerance);
        Assert.Equal(first, waterfall.Steps[0].Change, Tolerance);
        Assert.Equal(second, waterfall.Steps[1].Change, Tolerance);
        Assert.Equal(both, waterfall.Prediction, Tolerance);
        var prepared = waterfall.Figure.Prepare(Token);
        var bars = prepared.GetTable("increases");
        Assert.Equal(["1. age   +18.28", "2. group   +5.05"], bars.Values<string>("position"));
        Assert.Equal(100 * empty, bars.Values<double>("lower")[0], DrawnTolerance);
        Assert.Equal(100 * (empty + first), bars.Values<double>("upper")[0], DrawnTolerance);
        Assert.Equal(100 * (empty + first), bars.Values<double>("lower")[1], DrawnTolerance);
        Assert.Equal(100 * both, bars.Values<double>("upper")[1], DrawnTolerance);
        CheckPoints(waterfall, [100 * empty, 100 * (empty + first), 100 * both, 100 * both]);

        var svg = Svg(waterfall);
        Assert.Contains("Probability of success", svg, StringComparison.Ordinal);
        Assert.Contains("Training rows (n = 9)", svg, StringComparison.Ordinal);
        Assert.Contains("Reference mean   46.67%", svg, StringComparison.Ordinal);
        Assert.Contains("Prediction   70.00%", svg, StringComparison.Ordinal);
        Assert.Contains("percentage points", svg, StringComparison.Ordinal);
        var distribution = plots.CreateDistribution();
        Assert.Equal("age", distribution.Inputs[0].Name);
        Assert.Equal(first, distribution.Inputs[0].Values[0], Tolerance);
        Assert.Equal(result.GetValues(1)[0], distribution.Inputs[0].Values[1]);
        Assert.Contains("percentage points", Svg(distribution), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "+5.00", "55.00%", "increases", 50, 55)]
    [InlineData(-1, "-5.00", "45.00%", "decreases", 45, 50)]
    public void AProbabilityChartKeepsProbabilitiesAndDrawsPercentages(
        int sign, string change, string prediction, string layer, double lower, double upper)
    {
        // A reference of 0 has a probability of 0.50, so the one input changes it by 0.05.
        var result = Explain(ShapOutput.Probability, sign);
        var plots = ShapPlot.FromDense(result, ["dose"], "Untreated rows");
        var waterfall = plots.CreateWaterfall(0);
        var step = Assert.Single(waterfall.Steps);
        Assert.Equal(0.5, waterfall.BaseValue, 1e-15);
        Assert.Equal(0.5 + sign * 0.05, waterfall.Prediction, 1e-15);
        Assert.Equal(0.5, step.Start, 1e-15);
        Assert.Equal(sign * 0.05, step.Change, 1e-15);
        Assert.Equal(0.5 + sign * 0.05, step.End, 1e-15);

        // Each number is the one in the explanation, not a rounded or converted copy.
        Assert.Equal(result.BaseValue, waterfall.BaseValue);
        Assert.Equal(result.Predictions[0], waterfall.Prediction);
        Assert.Equal(result.GetValues(0)[0], Assert.Single(step.Members).Value);

        var labels = Labels(waterfall);
        Assert.Contains("Reference mean   50.00%", labels);
        Assert.Contains($"1. dose   {change}", labels);
        Assert.Contains($"Prediction   {prediction}", labels);
        Assert.Contains("Probability (%)   ·   Changes in percentage points", labels);
        var bars = waterfall.Figure.Prepare(Token).GetTable(layer);
        Assert.Equal(lower, Assert.Single(bars.Values<double>("lower")), 1e-13);
        Assert.Equal(upper, Assert.Single(bars.Values<double>("upper")), 1e-13);

        var distribution = plots.CreateDistribution();
        var series = Assert.Single(distribution.Inputs);
        Assert.Equal(result.GetValues(0)[0], Assert.Single(series.Values));
        Assert.Equal(0.05, series.MeanAbsoluteContribution, 1e-15);
        labels = Labels(distribution);
        Assert.Contains("dose   5.00", labels);
        Assert.Contains("Signed contribution (percentage points)   ·   Labels show mean magnitude", labels);
        Assert.DoesNotContain(labels, label => label.Contains('%', StringComparison.Ordinal));
        CheckPoints(distribution, [sign * 5]);
    }

    [Fact]
    public void ADistributionLabelsAMeanThatIsTooSmallForAProbability()
    {
        // Contributions of 0 and the smallest double have a mean of half that double, which rounds to zero. In percentage
        // points the mean is 50 times the smallest double.
        var result = Shap.ExactBinary(new Classifier(), Tensor.Create<double>([-746], [1, 1]),
            Tensor.Create<double>([-746, -745], [2, 1]), ShapOutput.Probability, cancellationToken: Token);
        var distribution = ShapPlot.FromDense(result, ["dose"], "Untreated rows").CreateDistribution();
        var series = Assert.Single(distribution.Inputs);
        Assert.Equal([0, double.Epsilon], series.Values);
        Assert.Equal(0, series.MeanAbsoluteContribution);
        Assert.Contains("dose   2.47E-322", Labels(distribution));
        Assert.Contains("dose   2.47E-322", distribution.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "+0.20", "0.20")]
    [InlineData(-1, "-0.20", "-0.20")]
    public void LogOddsAreNotConvertedToPercentages(int sign, string change, string prediction)
    {
        // The probabilities are the same as above, and ln(0.55 / 0.45) is about 0.2007.
        var plots = ShapPlot.FromDense(Explain(ShapOutput.LogOdds, sign), ["dose"], "Untreated rows");
        CheckUnconverted(plots, 0, sign * _logOdds, "0.00", change, prediction);
    }

    [Theory]
    [InlineData(1, "+0.05", "0.55")]
    [InlineData(-1, "-0.05", "0.45")]
    public void RegressionOutputsBetweenZeroAndOneAreNotConvertedToPercentages(int sign, string change, string prediction)
    {
        var result = Shap.Exact(new TestRegressor(1, values => 0.5 + values[0]), Tensor.Create<double>([0], [1, 1]),
            Tensor.Create<double>([sign * 0.05], [1, 1]), cancellationToken: Token);
        CheckUnconverted(ShapPlot.FromDense(result, ["dose"], "Controls", "kg"), 0.5, sign * 0.05, "0.50", change, prediction);
    }

    [Theory]
    [InlineData(PredictionScale.Probability, 100)]
    [InlineData(PredictionScale.LinearPredictor, 1)]
    [InlineData(PredictionScale.ExpectedSuccesses, 1)]
    public void OnlyTheProbabilitiesOfAFormulaAreDrawnAsPercentages(PredictionScale scale, double drawn)
    {
        var result = FormulaShap.Exact(Fit(), Training(), Rows([12, 8], ["B", "A"]), scale,
            trials: scale == PredictionScale.ExpectedSuccesses ? [1, 1] : null, cancellationToken: Token);
        var plots = ShapPlot.FromFormula(result, "Training rows");
        for (var row = 0; row < 2; row++)
        {
            var waterfall = plots.CreateWaterfall(row);
            Assert.Equal(result.BaseValues[row], waterfall.BaseValue);
            Assert.Equal(result.Predictions[row], waterfall.Prediction);
            foreach (var member in waterfall.Steps.SelectMany(step => step.Members))
            {
                Assert.Equal(result.GetValues(row)[member.Input], member.Value);
            }

            CheckPoints(waterfall, [drawn * waterfall.BaseValue, .. waterfall.Steps.Select(step => drawn * step.End),
                drawn * waterfall.Prediction]);
            Assert.Equal(drawn == 100, Labels(waterfall).Any(label => label.Contains('%', StringComparison.Ordinal)));
        }

        var inputs = plots.CreateDistribution().Inputs;
        Assert.All(inputs, input => Assert.Equal([result.GetValues(0)[input.Input], result.GetValues(1)[input.Input]], input.Values));
        CheckPoints(plots.CreateDistribution(), [.. inputs.SelectMany(input => input.Values).Select(value => drawn * value)]);
    }

    [Fact]
    public void EachQueryUsesItsOwnTrialCount()
    {
        var result = FormulaShap.Exact(Fit(), Training(), Rows([12, 12], ["B", "B"]),
            PredictionScale.ExpectedSuccesses, trials: [1, 25], cancellationToken: Token);
        var plots = ShapPlot.FromFormula(result, "Training rows");
        var second = plots.CreateWaterfall(1);
        Assert.Equal(25 * plots.CreateWaterfall(0).BaseValue, second.BaseValue, Tolerance);
        Assert.Equal(17.5, second.Prediction, Tolerance);
        Assert.Contains("Expected successes", Svg(second), StringComparison.Ordinal);
    }

    [Fact]
    public void OppositeChangesRetainBothSignsAndTieInInputOrder()
    {
        var model = new TestRegressor(4, values => values.Sum());
        var rows = Tensor.Create<double>([1, -2, 2, 0, 1, 2, -2, 0], [2, 4]);
        var result = Shap.Exact(model, Tensor.Create<double>([0, 0, 0, 0], [1, 4]), rows, cancellationToken: Token);
        var calls = model.Batches.Count;
        var longName = "Weight recorded at the first visit before the start of treatment";
        string[] names = ["constant", longName, "second", "unused"];
        var plots = ShapPlot.FromDense(result, names, "Controls", "kg");
        names[1] = "changed";
        var chart = plots.CreateDistribution();

        Assert.Equal([1, 2, 0, 3], chart.Inputs.Select(input => input.Input));
        Assert.Equal([2d, 2, 1, 0], chart.Inputs.Select(input => input.MeanAbsoluteContribution));
        Assert.Equal([-2d, 2], chart.Inputs[0].Values);
        Assert.Equal([2d, -2], chart.Inputs[1].Values);
        CheckPoints(chart, [-2, 2, 2, -2, 1, 1, 0, 0]);
        Assert.Contains(longName, Svg(chart), StringComparison.Ordinal);
        Assert.Contains("kg", Svg(chart), StringComparison.Ordinal);
        var waterfall = plots.CreateWaterfall(0);
        Assert.Equal([-2d, 2, 1, 0], waterfall.Steps.Select(step => step.Change));
        Assert.Equal(longName, waterfall.Steps[0].Name);
        var decreases = waterfall.Figure.Prepare(Token).GetTable("decreases");
        Assert.Equal([-2d], decreases.Values<double>("lower"));
        Assert.Equal([0d], decreases.Values<double>("upper"));
        Assert.Contains("unused   0.00", Svg(waterfall), StringComparison.Ordinal);
        Assert.Equal(calls, model.Batches.Count);
    }

    [Fact]
    public void RemainderRetainsItsSignedSumAndAllItsMembers()
    {
        var result = Sum(8, -5, 2, 0);
        var plots = ShapPlot.FromDense(result, ["a", "b", "c", "d"], "Controls");
        var waterfall = plots.CreateWaterfall(0, maxInputs: 2);
        Assert.Equal(2, waterfall.Steps.Length);
        var tail = waterfall.Steps[1];
        Assert.Equal(8, tail.Start);
        Assert.Equal(-3, tail.Change);
        Assert.Equal(waterfall.Prediction, tail.End);
        Assert.Equal(["b", "c", "d"], tail.Members.Select(member => member.Name));
        Assert.Equal([-5d, 2, 0], tail.Members.Select(member => member.Value));
        Assert.Contains("Other 3 inputs   -3.00", Svg(waterfall), StringComparison.Ordinal);
        Assert.Equal(5, Assert.Single(plots.CreateWaterfall(0, maxInputs: 1).Steps).Change);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(-3, -2)]
    [InlineData(3, -2)]
    [InlineData(0, 0)]
    public void AWaterfallLooksTheSameWhateverTheSignsOfItsChanges(double first, double second)
    {
        var root = XElement.Parse(Svg(ShapPlot.FromDense(Sum(first, second), ["a", "b"], "Controls").CreateWaterfall(0)));
        var ns = root.Name.Namespace;
        var strokes = root.Elements(ns + "path").Where(path => path.Attribute("stroke") is not null)
            .ToLookup(path => path.Attribute("stroke")!.Value, path => path.Attribute("stroke-dasharray")?.Value);

        // Increases are green, decreases are red and the line that joins them is gray.
        Assert.Equal(first > 0 || second > 0 ? [null] : [], strokes["#007571"]);
        Assert.Equal(first < 0 || second < 0 ? [null] : [], strokes["#b8441c"]);
        Assert.Equal(["1 4"], strokes["#758595"]);

        CheckDiscs(root);
    }

    [Fact]
    public void ADistributionDrawsDotsAndASolidZeroLine()
    {
        var root = XElement.Parse(Svg(ShapPlot.FromDense(Sum(3, -2), ["a", "b"], "Controls").CreateDistribution()));
        Assert.DoesNotContain(root.Descendants(), element => element.Attribute("stroke-dasharray") is not null);
        CheckDiscs(root);
    }

    [Fact]
    public void AWaterfallHasTheDefaultMarginOfPlot()
    {
        // The running total goes from 0 to 8, 3 and then 5.
        var waterfall = ShapPlot.FromDense(Sum(8, -5, 2, 0), ["a", "b", "c", "d"], "Controls").CreateWaterfall(0);
        Assert.Contains(" from -0.4 to 8.4.", waterfall.Figure.Prepare(Token).Summary, StringComparison.Ordinal);
        AxisClearance.Check(Svg(waterfall));
    }

    [Fact]
    public void ADistributionKeepsZeroInTheMiddleWithTheSameMargin()
    {
        // The largest contribution is -5, so the points could span 10. A twentieth of that is 0.5.
        var distribution = ShapPlot.FromDense(Sum(4, -5, 2, 0), ["a", "b", "c", "d"], "Controls").CreateDistribution();
        Assert.Contains(" from -5.5 to 5.5.", distribution.Figure.Prepare(Token).Summary, StringComparison.Ordinal);
        AxisClearance.Check(Svg(distribution), (0, 0));
        AxisClearance.Check(Svg(ShapPlot.FromDense(Sum(double.Epsilon), ["a"], "Controls").CreateDistribution()), (0, 0));
    }

    [Fact]
    public void ADistributionLimitIsTheNearestDouble()
    {
        var distribution = ShapPlot.FromDense(Sum(50), ["a"], "Controls").CreateDistribution();
        Assert.Contains(" from -55 to 55.", distribution.Figure.Prepare(Token).Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.MinValue)]
    [InlineData(-1.79e308)]
    [InlineData(double.MaxValue)]
    public void ContributionsAtTheLimitsOfADoubleAreClearOfTheAxisLines(double value)
    {
        AxisClearance.Check(Svg(ShapPlot.FromDense(Sum(value), ["a"], "Controls").CreateDistribution()), (0, 0));
    }

    [Theory]
    [InlineData(double.MinValue)]
    [InlineData(double.MaxValue)]
    public void AnUnchangedPredictionAtTheLimitsOfADoubleIsClearOfTheAxisLines(double value)
    {
        var row = Tensor.Create<double>([0], [1, 1]);
        var result = Shap.Exact(new TestRegressor(1, _ => value), row, row, cancellationToken: Token);
        AxisClearance.Check(Svg(ShapPlot.FromDense(result, ["dose"], "Controls").CreateWaterfall(0)));
    }

    [Theory]
    [InlineData(ShapOutput.Probability, " from 47.5 to 52.5.")]
    [InlineData(ShapOutput.LogOdds, " from -1 to 1.")]
    public void AnUnchangedPredictionShowsAtLeastOneUnitAtEachSide(ShapOutput scale, string limits)
    {
        var row = Tensor.Create<double>([0], [1, 1]);
        var plots = ShapPlot.FromDense(Shap.ExactBinary(new Classifier(), row, row, scale, cancellationToken: Token), ["dose"], "Untreated rows");
        Assert.Contains(limits, plots.CreateWaterfall(0).Figure.Prepare(Token).Summary, StringComparison.Ordinal);
        Assert.Contains(" from -1 to 1.", plots.CreateDistribution().Figure.Prepare(Token).Summary, StringComparison.Ordinal);
        AxisClearance.Check(Svg(plots.CreateWaterfall(0)));
        AxisClearance.Check(Svg(plots.CreateDistribution()), (0, 0));
    }

    [Fact]
    public void ConstantPredictionsStillShowEveryZero()
    {
        var plots = ShapPlot.FromDense(Sum(0, 0), ["Prediction", "b"], "Controls");
        Assert.Contains("1. Prediction   0.00", Svg(plots.CreateWaterfall(0)), StringComparison.Ordinal);
        Assert.Contains("b   0.00", Svg(plots.CreateDistribution()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ShapOutput.Probability, "Probability of class 7", 0.5)]
    [InlineData(ShapOutput.LogOdds, "Log odds of class 7", 0)]
    public void BinaryOutputNamesThePositiveClass(ShapOutput scale, string label, double start)
    {
        var result = Shap.ExactBinary(new Classifier(), Tensor.Create<double>([0], [1, 1]),
            Tensor.Create<double>([1], [1, 1]), scale, cancellationToken: Token);
        var plots = ShapPlot.FromDense(result, ["dose"], "Untreated rows");
        var waterfall = plots.CreateWaterfall(0);
        Assert.Equal(start, waterfall.BaseValue);
        Assert.Equal(result.Predictions[0], waterfall.Prediction);
        Assert.Contains(label, Svg(waterfall), StringComparison.Ordinal);
        Assert.Contains(label, Svg(plots.CreateDistribution()), StringComparison.Ordinal);
    }

    [Fact]
    public void CalculationLibrariesDoNotReferencePlot()
    {
        foreach (var library in new[] { typeof(ShapResult).Assembly, typeof(FormulaShapResult).Assembly })
        {
            Assert.DoesNotContain(library.GetReferencedAssemblies(),
                reference => reference.Name is "Axiotypic.Plot" or "Axiotypic.MachineLearning.Explainability.Plot");
        }
    }

    [Fact]
    public void InterceptOnlyFitHasNoChangesToRank()
    {
        var spec = Formula.Binomial("hits", 10).On(Formula.Intercept).Bind(Training());
        var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
        var result = FormulaShap.Exact(fit, Training(), Training(), PredictionScale.Probability, cancellationToken: Token);
        var plots = ShapPlot.FromFormula(result, "Training rows");
        var waterfall = plots.CreateWaterfall(0);
        Assert.Empty(waterfall.Steps);
        Assert.Equal(waterfall.BaseValue, waterfall.Prediction);
        Assert.Contains("Prediction   46.67%", Svg(waterfall), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => plots.CreateDistribution());
    }

    [Fact]
    public void InvalidNamesPopulationAndLimitsFailBeforePlotting()
    {
        var result = Sum(1, 2);
        Assert.Throws<ArgumentException>(() => ShapPlot.FromDense(result, ["only"], "Controls"));
        Assert.Throws<ArgumentException>(() => ShapPlot.FromDense(result, ["a", "a"], "Controls"));
        Assert.Throws<ArgumentException>(() => ShapPlot.FromDense(result, ["a", " "], "Controls"));
        Assert.Throws<ArgumentException>(() => ShapPlot.FromDense(result, ["a", "b"], ""));
        var plots = ShapPlot.FromDense(result, ["a", "b"], "Controls");
        Assert.Throws<ArgumentOutOfRangeException>(() => plots.CreateWaterfall(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => plots.CreateWaterfall(0, maxInputs: 0));
    }

    private static void CheckUnconverted(
        ShapPlot plots, double start, double change, string startLabel, string changeLabel, string predictionLabel)
    {
        var waterfall = plots.CreateWaterfall(0);
        var step = Assert.Single(waterfall.Steps);
        Assert.Equal(start, waterfall.BaseValue, 1e-15);
        Assert.Equal(change, step.Change, 1e-15);
        Assert.Equal(start + change, waterfall.Prediction, 1e-15);
        CheckPoints(waterfall, [start, start + change, start + change]);
        var distribution = plots.CreateDistribution();
        Assert.Equal(change, Assert.Single(Assert.Single(distribution.Inputs).Values), 1e-15);
        CheckPoints(distribution, [change]);

        var labels = Labels(waterfall);
        Assert.Contains($"Reference mean   {startLabel}", labels);
        Assert.Contains($"1. dose   {changeLabel}", labels);
        Assert.Contains($"Prediction   {predictionLabel}", labels);
        Assert.DoesNotContain([.. labels, .. Labels(distribution)], label =>
            label.Contains('%', StringComparison.Ordinal) || label.Contains("percent", StringComparison.OrdinalIgnoreCase));
    }

    private static ShapResult Explain(ShapOutput output, int sign) =>
        Shap.ExactBinary(new Classifier(), Tensor.Create<double>([0], [1, 1]),
            Tensor.Create<double>([sign * _logOdds], [1, 1]), output, cancellationToken: Token);

    // Each drawn label has a title with its text. Leave out those of the whole picture, which repeat the labels.
    private static string[] Labels(ShapChart chart)
    {
        var root = XElement.Parse(Svg(chart));
        return [.. root.Elements().Descendants(root.Name.Namespace + "title").Select(title => title.Value)];
    }

    private static void CheckPoints(ShapChart chart, double[] expected)
    {
        var layout = chart.Layout();
        var scale = Assert.Single(layout.Panels).X!;
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        stream.Position = 0;
        var root = XElement.Load(stream);
        var ns = root.Name.Namespace;
        // Plot places data symbols in direct child groups. Glyphs sit inside further transforms.
        var points = root.Elements(ns + "g").Elements(ns + "use").ToArray();
        Assert.Equal(expected.Length, points.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            // SVG rounds positions to a thousandth of a logical unit.
            Assert.Equal(scale.ToPosition(expected[i]), (double)points[i].Attribute("x")!, 0.001);
        }
    }

    /// <summary>Checks that the only marker is a disc, which is the only one made of curves.</summary>
    private static void CheckDiscs(XElement root)
    {
        var ns = root.Name.Namespace;
        var marker = root.Elements(ns + "g").Elements(ns + "use").Select(use => use.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!.Value)
            .Distinct();
        var outline = root.Descendants().Single(element => $"#{element.Attribute("id")?.Value}" == Assert.Single(marker));
        Assert.Contains("C", outline.Attribute("d")!.Value, StringComparison.Ordinal);
    }

    private static ShapChart[] LongCharts()
    {
        var plots = ShapPlot.FromDense(Sum(2, 1), [new string('W', 80), "b"], "Controls");
        return [plots.CreateWaterfall(0), plots.CreateDistribution()];
    }

    private static ImageBlock Image(IEnumerable<Block> blocks) => Assert.IsType<ImageBlock>(Assert.Single(blocks));

    private static string Svg(ImageBlock image)
    {
        using var stream = new MemoryStream();
        image.Source.WriteTo(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Svg(ShapChart chart)
    {
        using var stream = new MemoryStream();
        chart.Layout().WriteSvg(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static ShapResult Sum(params double[] values)
    {
        var reference = Tensor.Create(new double[values.Length], [1, values.Length]);
        var query = Tensor.Create(values, [1, values.Length]);
        return Shap.Exact(new TestRegressor(values.Length, x => x.Sum()), reference, query, cancellationToken: Token);
    }

    private static ReadOnlyDataFrame Training() =>
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
    ];

    private static ReadOnlyDataFrame Rows(double[] ages, string[] groups) =>
        [ReadOnlySeries.Create(groups, name: "group"), ReadOnlySeries.Create(ages, name: "age")];

    private static BinomialFit Fit()
    {
        var age = Formula.Continuous<double>("age", Center.Mean);
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        var spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(Training());
        return GeneralizedLinearModel.FitBinomial(spec, tolerance: 1e-13).GetFitOrThrow();
    }

    private sealed class Classifier() : BinaryClassificationModel(1, new LabelRule(7, 2))
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = features[i, 0];
            }
        }
    }
}
