// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Net;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

public partial class FigureContentTests
{
    private const string Summary = "X from 0.9 to 3.1. Y from 1.9 to 4.1. layer-1 (Points), 3 rows.";
    private static readonly Figure s_counts = Figure.Single(Plots.Points([1, 2, 3], [2, 4, 3])).WithTitle("Counts");

    // A text column on a numeric axis, and an infinite value.
    private static readonly Panel s_invalid = Panel.Create(
        Mark.Points(Column.Copy([0, 1]), Column.Copy(["low", "high"])),
        Mark.Line(Column.Copy([0, 1]), Column.Copy([1, double.PositiveInfinity])));

    [Fact]
    public void TwoFiguresOnOnePageKeepTheirOwnTitlesAndDescriptions()
    {
        var other = Figure.Single(Plots.Line([1, 2], [8, 9])).WithTitle("Rates").WithDescription("The rate rises <fast>.");
        using var output = new StringWriter();
        using (var page = new HtmlContentWriter(output) { Page = new HtmlPage("Study") })
        {
            page.Write(s_counts);
            page.Write(other);
        }

        var html = output.ToString();
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal);
        var images = HtmlImage().Matches(html);
        Assert.Equal(["Counts", "Rates"], images.Select(image => image.Groups["title"].Value));
        Assert.Equal([Summary, "The rate rises <fast>."], images.Select(image => WebUtility.HtmlDecode(image.Groups["alt"].Value)));

        // A screen reader or a browser that opens an image alone finds the same words in it.
        var files = images.Select(image => XDocument.Load(new MemoryStream(Convert.FromBase64String(image.Groups["data"].Value)))).ToArray();
        Assert.Equal(["Counts", "Rates"], files.Select(file => Text(file, "title")));
        // After the description, an SVG image lists the text that it draws.
        Assert.StartsWith(Summary + "\nCounts\n", Text(files[0], "desc"), StringComparison.Ordinal);
        Assert.StartsWith("The rate rises <fast>.\nRates\n", Text(files[1], "desc"), StringComparison.Ordinal);

        static string Text(XDocument file, string name) =>
            file.Root!.Elements().Single(element => element.Name.LocalName == name).Value;
    }

    [Fact]
    public void OnlyAWriterThatNeedsTheImageLaysOutTheFigure()
    {
        var layouts = 0;
        var content = s_counts.ToContent(ContentOptions.Default, figure =>
        {
            layouts++;
            return figure.Layout(new(640, 480), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture);
        });

        _ = TextContentWriter.Render(content);
        _ = MarkdownContentWriter.Render(content);
        Assert.Equal(0, layouts);
        _ = HtmlContentWriter.Render(content);
        Assert.Equal(1, layouts);
    }

    [Fact]
    public void AFigureThatFitsNoPageStillHasText()
    {
        // The public path, which a count of its layouts cannot reach.
        var figure = s_counts.WithTitle(new string('W', 500));
        Assert.Contains(Summary, TextContentWriter.Render(figure), StringComparison.Ordinal);
        Assert.Contains(Summary, figure.ToString(), StringComparison.Ordinal);
        _ = Assert.Throws<PlotException>(() => HtmlContentWriter.Render(figure));
    }

    [Fact]
    public void AnInvalidFigureFailsBeforeAnythingIsWritten()
    {
        using var output = new StringWriter();
        using (var page = new TextContentWriter(output))
        {
            Assert.Equal(2, Assert.Throws<PlotException>(() => page.Write(Figure.Single(s_invalid))).Diagnostics.Length);
            _ = Assert.Throws<PlotException>(() => page.Write(s_invalid));
        }

        Assert.Empty(output.ToString());
    }

    [Fact]
    public void ToStringMatchesTheTextWriter()
    {
        Assert.Equal($"Counts\n{Summary}\n", s_counts.ToString());
        Assert.Equal($"{Summary}\n", s_counts.Panels[0].ToString());
        var hostile = s_counts.WithTitle("A\u001B[2J\nB").WithDescription("One\ntwo");
        foreach (var value in new object[] { s_counts, s_counts.Panels[0], s_counts.Layout(TestContext.Current.CancellationToken), hostile, s_counts.WithTitle(" ") })
        {
            Assert.Equal(TextContentWriter.Render(value), value.ToString());
        }

        Assert.DoesNotContain('\u001B', hostile.ToString());
    }

    [Fact]
    public void ToStringGivesTheProblemsOfAnInvalidFigure()
    {
        // Source.Column rejects an unknown name before a figure exists. A column of a type that the axis lacks reaches the figure.
        var one = Figure.Single(Panel.Create(s_invalid.Layers[0])).WithTitle("Doses");
        Assert.False(one.TryPrepare(out _, out var problems));
        Assert.Equal($"Doses\n{Assert.Single(problems).Message}\n", one.ToString());

        var two = Figure.Single(s_invalid);
        Assert.False(two.TryPrepare(out _, out problems));
        Assert.Equal($"The figure has 2 problems.\n\n- {problems[0].Message}\n- {problems[1].Message}\n", two.ToString());
        Assert.Equal(two.ToString(), s_invalid.ToString());
    }

    [Fact]
    public void ToStringListsAtMostTenProblems()
    {
        var values = Enumerable.Repeat(double.PositiveInfinity, 1000).ToArray();
        var text = Figure.Single(Plots.Points(values, new int[1000])).ToString();
        Assert.StartsWith("The figure has 1000 problems.\n", text, StringComparison.Ordinal);
        Assert.EndsWith("- 990 more.\n", text, StringComparison.Ordinal);
        Assert.Equal(11, text.Split('\n').Count(line => line.StartsWith("- ", StringComparison.Ordinal)));
    }

    [Fact]
    public void ATerminalSavesAPageWithTheFigureAndItsTables()
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-plot-");
        try
        {
            using var output = new StringWriter();
            using (var page = new ConsoleContentWriter(output) { Files = SavedFiles.Always, FileDirectory = directory.FullName })
            {
                page.Write(Figure.Single(Plots.BoxPlot([1.0, 2, 3])).WithTitle("Doses"));
            }

            var file = Assert.Single(directory.GetFiles());
            Assert.Contains(file.FullName, output.ToString(), StringComparison.Ordinal);
            var html = File.ReadAllText(file.FullName);
            Assert.Contains("data:image/svg+xml;base64,", html, StringComparison.Ordinal);
            Assert.Contains("median", html, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void MarkdownLinksToAFileThatExists()
    {
        var directory = Directory.CreateTempSubdirectory("axiotypic-plot-");
        try
        {
            using var output = new StringWriter();
            using (var page = new MarkdownContentWriter(output) { Images = new ImageFolder(directory.FullName, "images") })
            {
                page.Write(s_counts);
            }

            var link = MarkdownImage().Match(output.ToString());
            Assert.Equal(Summary, link.Groups["alt"].Value.Replace(@"\", "", StringComparison.Ordinal));
            var name = Assert.Single(directory.GetFiles()).Name;
            Assert.Equal($"images/{name}", link.Groups["address"].Value);
            Assert.Equal("counts.svg", name);
            using var expected = new MemoryStream();
            s_counts.WriteSvg(expected);
            Assert.Equal(expected.ToArray(), File.ReadAllBytes(Path.Combine(directory.FullName, name)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ALayoutKeepsItsSizeAndHasNoTables()
    {
        var layout = Figure.Single(Panel.Create(Mark.Counts(Column.Copy(["a", "b", "a"])))).WithTitle("Letters")
            .Layout(new(300, 200), Figure.DefaultTextStyle(), CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);
        var image = Image(layout);
        Assert.Equal("Letters", image.Title);
        Assert.Empty(image.Data.Blocks);
        using var output = new MemoryStream();
        image.Source.WriteTo(output);
        using var expected = new MemoryStream();
        layout.WriteSvg(expected);
        Assert.Equal(expected.ToArray(), output.ToArray());
    }

    [Fact]
    public void ARowLimitKeepsTheFirstAndLastRowsOfATable()
    {
        // Each value once, so row i of the table is the value i and i + 1 of 100 observations.
        var figure = Figure.Single(Plots.Ecdf([.. Enumerable.Range(0, 100)]));
        var table = Assert.Single(Tables(figure, new() { MaxRows = 5 }));
        Assert.Equal(["value", "count", "probability"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal(["0", "1", "2", "98", "99"], table.Rows.Select(row => row[0].ToString()));
        Assert.Equal(["0.01", "0.02", "0.03", "0.99", "1"], table.Rows.Select(row => row[2].ToString()));
        Assert.Equal(new OmittedRows(3, 95), table.Omitted);

        var whole = Assert.Single(Tables(figure, new() { MaxRows = null }));
        Assert.Equal(100, whole.Rows.Length);
        Assert.Null(whole.Omitted);
    }

    [Fact]
    public void ATableRoundsAndUsesTheCultureOfTheOptions()
    {
        var options = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE"), MaxDigits = 3 };
        var table = Assert.Single(Tables(Figure.Single(Plots.Ecdf([0.5, 1.23456, 2])), options));
        Assert.Equal(["0,5", "1,23", "2"], table.Rows.Select(row => row[0].ToString()));
        Assert.Equal("0,333", table.Rows[0][2].ToString());
        Assert.Equal(3, table.RoundedDigits);
    }

    [Fact]
    public void EachPanelNamesItsTables()
    {
        var titled = Panel.Create(Mark.RangeY([1], [3], [5], caps: false).WithTitle("Limits"));
        var figure = Figure.Grid(1, 3, titled, null, Panel.Create(Mark.Counts(Column.Copy(["a"]))));
        Assert.Equal(["panel-1, Limits", "panel-3, layer-1"], Tables(figure, ContentOptions.Default).Select(table => table.Title!.ToString()));

        // The layers of the counts figure draw what the caller gave, so there is no table behind them.
        Assert.Empty(Image(s_counts).Data.Blocks);
    }

    [Fact]
    public void ATableShowsTheLabelsOfItsCategories()
    {
        var levels = CategorySet.CreateOrdered(40, 10, 70);
        var series = Series.Create([70, 40, 70], "route", levels).WithValueLabels([new(40, "Oral"), new(10, "Nasal"), new(70, "Other")]);
        var routes = Column.FromSeries(series);
        var counts = Assert.Single(Tables(Figure.Single(Panel.Create(Mark.Counts(routes))), ContentOptions.Default));
        Assert.Equal([["Oral", "1"], ["Nasal", "0"], ["Other", "2"]], Cells(counts));
        Assert.Equal(CellAlignment.Start, counts.Columns[0].Alignment);

        var ranges = Mark.RangeY(routes, Column.Copy([1, 2, 3]), Column.Copy([4, 5, 6]), caps: false);
        Assert.Equal(["Other", "Oral", "Other"], Cells(Assert.Single(Tables(Figure.Single(Panel.Create(ranges)), ContentOptions.Default))).Select(row => row[0]));

        // The labels also stay when the table leaves a row out.
        var partial = Mark.RangeY(routes, Column.Copy([1, double.NaN, 3]), Column.Copy([4.0, 5, 6]), caps: false);
        var kept = Assert.Single(Tables(Figure.Single(Panel.Create(partial)), ContentOptions.Default));
        Assert.Equal([["Other", "1", "4"], ["Other", "3", "6"]], Cells(kept));
        Assert.Equal("Leaves out 1 observation with a missing value.", Assert.Single(kept.Notes).ToString());

        var boxes = Tables(Figure.Single(Plots.BoxPlot(routes, Column.Copy([1, 2, 3]))), ContentOptions.Default);
        Assert.Equal(["Oral", "Other"], Cells(Assert.Single(boxes)).Select(row => row[0]));
    }

    [Fact]
    public void OutliersHaveATableOfTheirOwn()
    {
        // The quartiles of the first box are 1.5 and 3.5, so its fences are -1.5 and 6.5.
        string[] groups = ["a", "b", "a", "a", "a", "a", "a", "a"];
        int[] values = [100, 5, 1, 2, 3, 4, 3, -50];
        var figure = Figure.Single(Plots.BoxPlot(groups, values));
        var tables = Tables(figure, ContentOptions.Default);
        Assert.Equal(["layer-1", "layer-1, outliers"], tables.Select(table => table.Title!.ToString()));
        var prepared = figure.Prepare(TestContext.Current.CancellationToken).GetTable("layer-1");
        Assert.Equal([0, 7], prepared.OutlierRows[0]);
        var outliers = tables[0].Columns.Select(column => column.Text.ToString()).ToList().IndexOf("outliers");
        Assert.Equal(["2", "0"], Cells(tables[0]).Select(row => row[outliers]));
        Assert.Equal([["a", "0", "100"], ["a", "7", "-50"]], Cells(tables[1]));
    }

    [Fact]
    public void TheOutlierTableKeepsDecimalDigitsAndSourceRowsAcrossBoxes()
    {
        // All quartiles are zero. Only A and C have outliers, two each in source order.
        string[] groups = ["A", "B", "C", "A", "B", "C", .. Enumerable.Repeat("A", 8), .. Enumerable.Repeat("B", 8), .. Enumerable.Repeat("C", 8)];
        decimal[] values = [1.000000000000000000000000001m, 0, 2, -2, 0, 4, .. new decimal[24]];
        var figure = Figure.Single(Plots.BoxPlot(groups, values));
        var outliers = Tables(figure, new() { MaxRows = 3, MaxDigits = 3 })[1];

        Assert.Equal([["A", "0", "1.000000000000000000000000001"], ["A", "3", "-2"], ["C", "5", "4"]], Cells(outliers));
        Assert.Equal(new OmittedRows(2, 1), outliers.Omitted);
        Assert.Null(outliers.RoundedDigits);
    }

    [Fact]
    public void TheOutlierTableFormatsSinglePrecisionValuesLikeOtherObservations()
    {
        var figure = Figure.Single(Plots.BoxPlot([0.1f, 0, 0, 0, 0]));
        var outliers = Tables(figure, new() { MaxDigits = null })[1];

        Assert.Equal("0.1", Assert.Single(outliers.Rows)[2].ToString());
    }

    [Fact]
    public void ATableSaysHowManyObservationsItLeavesOut()
    {
        var histogram = Mark.Histogram(
            Column.Copy([-5, 0.5, 1.5, 9, 10, double.NaN]), Bins.Edges([0.0, 1, 2]), HistogramScale.Count, MissingValues.Omit);
        var table = Assert.Single(Tables(Figure.Single(Panel.Create(histogram)), ContentOptions.Default));
        Assert.Equal(
            [
                "Leaves out 1 observation with a missing value.",
                "Leaves out 1 observation below the first edge.",
                "Leaves out 2 observations above the last edge.",
            ],
            table.Notes.Select(note => note.ToString()));

        // With no observation inside its edges, a histogram has no table.
        var empty = Figure.Single(Panel.Create(Mark.Histogram([9.0], Bins.Edges([0.0, 1]), HistogramScale.Count)));
        Assert.Empty(Image(empty).Data.Blocks);
    }

    [Fact]
    public void AMissingColorValueIsNotWrittenAsZero()
    {
        var points = Mark.Points([1, 2, 3], [4, 5, 6]).WithColorValues(Column.FromNullable((int?[])[0, null, 7]));
        var table = Assert.Single(Tables(Figure.Single(Panel.Create(points)), ContentOptions.Default));

        Assert.Equal([["1", "4", "0"], ["2", "5", "NaN"], ["3", "6", "7"]], Cells(table));
    }

    [Fact]
    public void ASampledFunctionKeepsTheRowsWithNoFiniteValue()
    {
        var figure = Figure.Single(Plots.Function(x => 1 / x, new(-1, 1), 3));
        var table = Assert.Single(Tables(figure, ContentOptions.Default));
        Assert.Equal([["-1", "-1"], ["0", "NaN"], ["1", "1"]], Cells(table));
        Assert.Equal([true, false, true], figure.Prepare(TestContext.Current.CancellationToken).GetTable("layer-1").Present("y"));

        var surface = Figure.Single(Plots.Surface((x, y) => y / x, new(-1, 1), new(1, 2), 3, 2)).Prepare(TestContext.Current.CancellationToken).GetTable("surface");
        Assert.Equal([true, false, true, true, false, true], surface.Present("z"));
        Assert.Equal("The function has no finite value in 1 row.", Assert.Single(table.Notes).ToString());
    }

    [Fact]
    public void ContoursGiveTheirPointsAndSayWhatIsMissing()
    {
        var values = new ReadOnlyTensorSpan<double>([0, 1, 2, 1, 2, double.NaN], [2, 3]);
        var figure = Figure.Single(Panel.Create(Mark.Contours([0, 1, 2], [0, 1], values, [0.5, 2.5, 3.5])));
        var table = Assert.Single(Tables(figure, ContentOptions.Default));
        Assert.Equal(["level", "line", "x", "y"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal([["0.5", "1", "0", "0.5"], ["0.5", "1", "0.5", "0"]], Cells(table));
        Assert.Equal(
            ["The grid has no finite value at 1 position.", "No line at levels 2.5, 3.5."],
            table.Notes.Select(note => note.ToString()));

        // A comma cannot both separate the levels and start their decimals.
        var german = Assert.Single(Tables(figure, new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }));
        Assert.Equal("No line at levels 2,5; 3,5.", german.Notes[1].ToString());

        // A table with no row still has its notes.
        var empty = Assert.Single(Tables(Figure.Single(Panel.Create(Mark.Contours([0, 1, 2], [0, 1], values, [9]))), ContentOptions.Default));
        Assert.Empty(empty.Rows);
        Assert.Equal("No line at level 9.", empty.Notes[1].ToString());
    }

    [Fact]
    public void ASurfaceGivesItsPositionsAndSaysHowManyAreMissing()
    {
        var values = new ReadOnlyTensorSpan<double>([0, 1, 2, 1, 2, double.NaN], [2, 3]);
        var table = Assert.Single(Tables(Figure.Single(Plots.Surface([0, 1, 2], [0, 1], values)), ContentOptions.Default));
        Assert.Equal(["x", "y", "z"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal(["2", "0", "2"], Cells(table)[2]);
        Assert.Equal(["0", "1", "1"], Cells(table)[3]);
        Assert.Equal(6, table.Rows.Length);
        Assert.Equal("The grid has no finite value at 1 position.", Assert.Single(table.Notes).ToString());
    }

    [Fact]
    public void AResidualPlotGivesItsFittedValuesAndResiduals()
    {
        var table = Assert.Single(Tables(Figure.Single(Plots.Residuals([1.0, 2, 3], [0.5, -0.25, 0])), ContentOptions.Default));
        Assert.Equal(["fitted", "residual"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal([["1", "0.5"], ["2", "-0.25"], ["3", "0"]], Cells(table));
        Assert.Empty(table.Notes);
    }

    [Fact]
    public void TheTableOfABandGivesItsLevelAndCoverage()
    {
        // The limit on digits must not turn this level into 1.
        var interval = new BandInterval(IntervalKind.MeanConfidence, 0.99999999, IntervalCoverage.Simultaneous);
        var band = Mark.Band([1, 2], [3, 4], [5, 6], interval);
        var table = Assert.Single(Tables(Figure.Single(Panel.Create(band)), ContentOptions.Default));
        Assert.Equal([["1", "3", "5"], ["2", "4", "6"]], Cells(table));
        Assert.Equal(
            "The limits give a simultaneous confidence band for the mean, level 0.99999999.",
            Assert.Single(table.Notes).ToString());
    }

    [Fact]
    public void AQqPlotGivesItsQuantilesAndObservations()
    {
        var table = Assert.Single(Tables(Figure.Single(Plots.QqPlot([3, 1, 2], NormalDistribution.Standard)), new() { MaxDigits = 3 }));
        var names = table.Columns.Select(column => column.Text.ToString()).ToList();
        var (theoretical, observed) = (names.IndexOf("theoretical"), names.IndexOf("observed"));
        Assert.Equal(["-0.967", "0", "0.967"], table.Rows.Select(row => row[theoretical].ToString()));
        Assert.Equal(["1", "2", "3"], table.Rows.Select(row => row[observed].ToString()));
    }

    [Fact]
    public void EveryNumberTypeFollowsTheLimitOnDigits()
    {
        CheckNumbers([1.25f, 1.23456789f], "1.235", "1.25");
        CheckNumbers<NaFloat<double>>([1.25, 1.23456789], "1.235", "1.25");
        CheckNumbers<NaFloat<float>>([1.25f, 1.23456789f], "1.235", "1.25");
        CheckNumbers<NFloat>([1.25f, (NFloat)1.23456789], "1.235", "1.25");
        CheckNumbers([(BFloat16)1.25f, (BFloat16)2.5f], "1.25", "2.5");
        CheckNumbers<NaInt<int>>([-7, 1234567], "-7", "1234567");
        CheckNumbers([1.25m, 1.23456789m], "1.23456789", "1.25"); // Exact, so it is never rounded.
    }

    [Fact]
    public void AWholeNumberBeyondTheReachOfADoubleKeepsItsDigits()
    {
        // The median is the value itself, and no double holds it.
        const long value = (1L << 53) + 1;
        var table = Assert.Single(Tables(Figure.Single(Plots.BoxPlot([value])), new() { MaxDigits = null }));
        var median = table.Columns.Select(column => column.Text.ToString()).ToList().IndexOf("median");
        Assert.Equal("9007199254740993", table.Rows[0][median].ToString());
    }

    private static void CheckNumbers<T>(T[] values, params string[] expected)
        where T : notnull
    {
        var table = Assert.Single(Tables(Figure.Single(Plots.Ecdf(values)), new() { MaxDigits = 4 }));
        Assert.Equal(expected, table.Rows.Select(row => row[0].ToString()));
        Assert.Equal(CellAlignment.End, table.Columns[0].Alignment);
    }

    private static ImageBlock Image(IContentSource source, ContentOptions? options = null) =>
        Assert.IsType<ImageBlock>(Assert.Single(source.ToContent(options ?? ContentOptions.Default).Blocks));

    private static TableBlock[] Tables(Figure figure, ContentOptions options) =>
        [.. Image(figure, options).Data.Blocks.Select(block => Assert.IsType<TableBlock>(block))];

    private static string[][] Cells(TableBlock table) => [.. table.Rows.Select(row => row.Select(cell => cell.ToString()).ToArray())];

    [GeneratedRegex("<img alt=\"(?<alt>[^\"]*)\" src=\"data:image/svg\\+xml;base64,(?<data>[^\"]*)\"><figcaption>(?<title>[^<]*)</figcaption>")]
    private static partial Regex HtmlImage();

    [GeneratedRegex(@"!\[(?<alt>.*)\]\((?<address>[^)]*)\)")]
    private static partial Regex MarkdownImage();
}
