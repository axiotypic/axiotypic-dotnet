// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

/// <summary>What a frame, a series and a set of statistics show when a program prints them.</summary>
public sealed class DataContentTests
{
    private static readonly DateTime s_day = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AFrameShowsEveryKindOfValueAndItsSize()
    {
        var table = Table(Mixed());

        Assert.Equal("trial", table.Title?.ToString());
        Assert.Equal(["dose", "x", "site", "group", "day", "time", "fee"], table.Columns.Select(column => column.Text.ToString()));
        Assert.Equal(
            [
                ["1234568", "1.5", "north", "low", "2026-12-08", "2026-12-08 00:00:00", "1.10"],
                ["NA", "NaN", "NULL", "NA", "2026-12-09", "2026-12-08 01:30:00", "2.123456789"],
                ["0.333333", "-0.25", "", "high", "2026-12-10", "NA", "3"],
            ],
            Cells(table));
        Assert.Equal(6, table.RoundedDigits);
        Assert.Equal("3 rows and 7 columns.", Assert.Single(table.Notes).ToString());
        Assert.Null(table.Omitted);
        Assert.True(table.CanDropColumns);
        // Numbers go to the end, although two of these columns also hold a word.
        Assert.Equal(
            [CellAlignment.End, CellAlignment.End, CellAlignment.Start, CellAlignment.Start, CellAlignment.Start, CellAlignment.Start, CellAlignment.End],
            table.Columns.Select(column => column.Alignment));
    }

    [Fact]
    public void BothKindsOfFrameAndSeriesShowTheSame()
    {
        var frame = Mixed();

        Assert.Equal(frame.ToString(), frame.AsReadOnly().ToString());
        Assert.Equal(frame[0].ToString(), frame[0].AsReadOnly().ToString());
    }

    [Fact]
    public void ToStringGivesTheTextOfTheContentInEveryCulture()
    {
        var frame = Mixed();
        var text = TextContentWriter.Render(frame);
        Assert.Contains("NaN", text, StringComparison.Ordinal);

        foreach (var culture in new[] { "", "de-DE", "ar-SA" })
        {
            Assert.Equal(text, SeriesValuePrintingTests.Printed(frame, culture));
            Assert.Equal(frame[0].ToString(), SeriesValuePrintingTests.Printed(frame[0], culture));
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    [InlineData(80)]
    public void ATerminalShowsWhatFits(int width)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var page = new ConsoleContentWriter(output) { Terminal = new() { Width = width } })
        {
            page.Write(Mixed());
        }

        var text = output.ToString();
        Assert.All(text.Split('\n'), line => Assert.True(line.Length <= width, line));
        Assert.Contains("1234568", text, StringComparison.Ordinal);
        Assert.Equal(width < 80, text.Contains("of 7 columns", StringComparison.Ordinal));
        Assert.Contains("3 rows and 7", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ACellShowsTheTextOfItsValue()
    {
        // The dates are the exception. In place of 02/29/2024, which could be read in two ways, they have the ISO form.
        foreach (var (value, text) in SeriesValuePrintingTests.Recorded)
        {
            var expected = !text.Contains("2024", StringComparison.Ordinal) ? text
                : value.DataType is SeriesDataType.DateOnly or SeriesDataType.NaDateOnly ? "2024-02-29"
                : value.DataType is SeriesDataType.DateTime64 or SeriesDataType.NaDateTime64 ? "2024-02-29 13:45:30.25"
                : value.DataType is SeriesDataType.DateTimeOffset or SeriesDataType.NaDateTimeOffset ? "2024-02-29 13:45:30 +00:00"
                : "2024-02-29 13:45:30";
            Assert.Equal($"{value.DataType} {expected}", $"{value.DataType} {Cell(value, new() { MaxDigits = null })}");
        }
    }

    [Fact]
    public void OnlyFloatingPointNumbersAreRounded()
    {
        var options = new ContentOptions { MaxDigits = 2 };

        Assert.Equal("1.2", Cell(1.2345, options));
        Assert.Equal("1.2", Cell(1.2345f, options));
        Assert.Equal("1.2", Cell((Half)1.2345, options));
        Assert.Equal("1.2", Cell((NaFloat<double>)1.2345, options));
        Assert.Equal("1.2", Cell((NaFloat<float>)1.2345f, options));
        Assert.Equal("1.2", Cell((NaFloat<Half>)(Half)1.2345, options));
        Assert.Equal("1.2345", Cell(1.2345m, options));
        Assert.Equal("1.2345", Cell((NaValue<decimal>)1.2345m, options));
        Assert.Equal("12345", Cell(12345, options));
        Assert.Equal("1.2345", Cell("1.2345", options));
        Assert.Null(Table(Series.Create([12345]), options).RoundedDigits);
        Assert.Equal(2, Table(Series.Create([1.2345]), options).RoundedDigits);
    }

    [Fact]
    public void TheOptionsChooseTheCultureButNotTheWords()
    {
        var german = Cells(Table(Mixed(), new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }));
        Assert.Equal(("1,5", "08.12.2026"), (german[0][1], german[0][4]));
        Assert.Equal(["NA", "NaN", "NULL", "NA"], german[1][..4]);

        // This culture has a word of its own for NaN.
        var arabic = Cells(Table(Mixed(), new() { FormatProvider = CultureInfo.GetCultureInfo("ar-SA") }));
        Assert.Equal(["NA", "NaN", "NULL", "NA"], arabic[1][..4]);
    }

    [Theory]
    [InlineData(1, new[] { 0 })]
    [InlineData(2, new[] { 0, 9 })]
    [InlineData(5, new[] { 0, 1, 2, 8, 9 })]
    [InlineData(9, new[] { 0, 1, 2, 3, 4, 6, 7, 8, 9 })]
    [InlineData(10, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    [InlineData(null, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    public void TheFirstAndLastRowsShowUnderTheLimit(int? most, int[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var series = Series.Create(Enumerable.Range(0, 10).ToArray(), "i");
        var options = new ContentOptions { MaxRows = most };
        foreach (var table in new[] { Table(series, options), Table(DataFrame.Create(series), options) })
        {
            Assert.Equal(expected, Cells(table).Select(row => int.Parse(row[0], CultureInfo.InvariantCulture)));
            Assert.Equal(expected.Length is 10 ? null : new OmittedRows((expected.Length + 1) / 2, 10 - expected.Length), table.Omitted);
        }
    }

    [Fact]
    public void OnlyTheRowsThatShowAreRead()
    {
        var column = new CountingSeries(1_000_000);
        _ = DataFrame.Create(column).ToString();
        Assert.Equal(20, column.Reads);
        _ = column.ToString();
        Assert.Equal(40, column.Reads);
    }

    [Fact]
    public void AMillionRowsCostWhatAThousandDo()
    {
        var small = Rows(1_000);
        var large = Rows(1_000_000);
        // The first call also pays for what the library keeps.
        _ = small.ToString();

        double expected = AllocationCounter.Allocated(small.ToString);
        double actual = AllocationCounter.Allocated(large.ToString);

        Assert.InRange(actual / expected, 0.99, 1.01);

        // The values repeat, so that the rows of both frames that show have equally long text.
        static DataFrame Rows(int count) =>
        [
            Series.Create(Enumerable.Range(0, count).Select(row => (row % 10) / 7d).ToArray(), "x"),
            Series.Create(Enumerable.Range(0, count).Select(row => row % 10).ToArray(), "i"),
            Series.Create(Enumerable.Range(0, count).Select(row => row % 2 is 0 ? "even" : "odd").ToArray(), "text"),
            Series.Create(Enumerable.Range(0, count).Select(row => s_day.AddDays(row % 10)).ToArray(), "day"),
        ];
    }

    [Fact]
    public void AFrameWithManyColumnsShowsTheFirstAndLast()
    {
        var frame = DataFrame.Create([.. Enumerable.Range(1, 1_000).Select(number => (Series)Series.Create([number], $"c{number}"))], name: null);

        var text = frame.ToString();

        Assert.Contains("  c50  ...  c951  ", text, StringComparison.Ordinal);
        Assert.Contains("1 row and 1,000 columns.\n900 of 1,000 columns are not shown.\n", text, StringComparison.Ordinal);
        Assert.Contains("  c500  ", TextContentWriter.Render(frame, new() { MaxColumns = null }), StringComparison.Ordinal);
    }

    /// <summary>The content holds every column, so it gives the text that the writer must also give for the frame itself.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(8)]
    public void AWriterShowsTheSameForAFrameAsForItsWholeContent(int count)
    {
        // The third, fourth and last columns lose digits. So whether the table needs a note depends on the limit and the width.
        var frame = new DataFrame("wide");
        for (var column = 0; column < count; column++)
        {
            var isRounded = column is 2 or 3 or 7;
            frame.Add(Series.Create(
                Enumerable.Range(0, 30).Select(row => isRounded ? row / 7d : row * Math.Pow(10, column % 3)).ToArray(), $"c{column}"));
        }

        foreach (int? most in new int?[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, null })
        {
            var options = new ContentOptions { MaxColumns = most, MaxRows = 3 };
            foreach (var source in new IContentSource[] { frame, frame.AsReadOnly() })
            {
                var content = source.ToContent(options);
                Assert.Equal(count, Assert.IsType<TableBlock>(Assert.Single(content.Blocks)).Columns.Length);
                foreach (var (name, render) in Formats())
                {
                    var text = render(source, options);
                    Assert.Equal($"{name} {most}\n{render(content, options)}", $"{name} {most}\n{text}");
                    // A narrow terminal breaks the notes into lines.
                    if (name is "text")
                    {
                        Assert.Contains($"\n30 rows and {count} column", text, StringComparison.Ordinal);
                        Assert.Equal(most < count, text.Contains($"\n{count - most} of {count} columns ", StringComparison.Ordinal));
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(1, new[] { 0 })]
    [InlineData(2, new[] { 0, 9 })]
    [InlineData(5, new[] { 0, 1, 2, 8, 9 })]
    [InlineData(6, new[] { 0, 1, 2, 7, 8, 9 })]
    [InlineData(null, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    public void AWriterReadsAndFormatsOnlyTheColumnsThatItCanShow(int? most, int[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var formatted = 0;
        var options = new ContentOptions
        {
            MaxColumns = most,
            MaxRows = 3,
            Formatters = ContentFormatters.Empty.With<int>((value, inner) =>
            {
                formatted++;
                return inner.GetContent(value);
            }),
        };
        foreach (var (name, render) in Formats())
        {
            CountingSeries[] columns = [.. Enumerable.Range(0, 10).Select(_ => new CountingSeries(50))];
            var frame = DataFrame.Create([.. columns]);
            formatted = 0;

            _ = render(frame, options);

            Assert.Equal(
                (name, string.Join(' ', Enumerable.Range(0, 10).Select(column => expected.Contains(column) ? 3 : 0)), 3 * expected.Length),
                (name, string.Join(' ', columns.Select(column => column.Reads)), formatted));
        }
    }

    [Fact]
    public void AValueInAColumnThatDoesNotShowCannotStopTheWriter()
    {
        var frame = DataFrame.Create(Series.Create([1], "a"), Series.Create([2.5], "b"), Series.Create([3], "c"));
        var options = new ContentOptions
        {
            MaxColumns = 2,
            Formatters = ContentFormatters.Empty.With<double>((_, _) => throw new InvalidOperationException("bad")),
        };

        Assert.All(Formats(), format => Assert.Contains("...", format.Render(frame, options), StringComparison.Ordinal));
        Assert.All(
            Formats(),
            format => Assert.Throws<InvalidOperationException>(() => format.Render(frame, options with { MaxColumns = 3 })));

        // The content is for any writer, so it needs every value.
        Assert.Throws<InvalidOperationException>(() => frame.ToContent(options));
    }

    [Fact]
    public void ContentThatCanBeUsedAgainHasEveryColumn()
    {
        var frame = DataFrame.Create([.. Enumerable.Range(0, 9).Select(number => (Series)Series.Create([number], $"c{number}"))], name: null);
        var few = new ContentOptions { MaxColumns = 2 };
        var all = new ContentOptions { MaxColumns = null };
        var whole = TextContentWriter.Render(frame, all);
        Assert.Contains("  c4  ", whole, StringComparison.Ordinal);

        Assert.Equal(whole, TextContentWriter.Render(frame.ToContent(few), all));
        Assert.Equal(whole, TextContentWriter.Render(few.GetContent(frame), all));

        // The live writer of a report shows two columns, and the document shows them all.
        using var live = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using var page = new TextContentWriter(live, few);
        var report = new ContentReport("Report", page);
        report.AddSection("Data").Write(frame);
        Assert.Contains("7 of 9 columns are not shown.", live.ToString(), StringComparison.Ordinal);
        Assert.EndsWith(whole, TextContentWriter.Render(report, all), StringComparison.Ordinal);

        // A formatter can look for a column by its name.
        var seen = 0;
        _ = TextContentWriter.Render(frame, few with
        {
            Formatters = ContentFormatters.Empty.With<DataFrame>((value, inner) =>
            {
                var content = inner.GetContent(value);
                seen = ((TableBlock)content.Blocks[0]).Columns.Length;
                return content;
            }),
        });
        Assert.Equal(9, seen);
    }

    [Fact]
    public void AFormatterThatCountsItsCallsCountsEveryColumnOnlyInTheContent()
    {
        var frame = DataFrame.Create(Series.Create([0], "a"), Series.Create([0], "b"), Series.Create([0], "c"));

        // The whole content numbers the columns from 1 to 3, and the writer then leaves out the second.
        Assert.StartsWith("a  ...  c\n-  ---  -\n1  ...  2\n", TextContentWriter.Render(frame, Counting()), StringComparison.Ordinal);
        var options = Counting();
        Assert.StartsWith(
            "a  ...  c\n-  ---  -\n1  ...  3\n", TextContentWriter.Render(frame.ToContent(options), options), StringComparison.Ordinal);

        static ContentOptions Counting()
        {
            var calls = 0;
            return new()
            {
                MaxColumns = 2,
                Formatters = ContentFormatters.Empty.With<int>(
                    (_, _) => RichContent.Create(new ParagraphBlock((++calls).ToString(CultureInfo.InvariantCulture)))),
            };
        }
    }

    [Fact]
    public void TenThousandColumnsCostWhatAThousandDo()
    {
        var small = Columns(1_000);
        var large = Columns(10_000);
        _ = small.ToString();

        double expected = AllocationCounter.Allocated(small.ToString);
        double actual = AllocationCounter.Allocated(large.ToString);

        Assert.InRange(actual / expected, 0.99, 1.01);

        static DataFrame Columns(int count)
        {
            Series[] columns = [.. Enumerable.Range(0, count).Select(column => Series.Create([column % 10 / 7d, 2], $"c{column % 10}"))];
            return DataFrame.Create(columns);
        }
    }

    [Fact]
    public void EmptyDataSaysWhatItIs()
    {
        Assert.Equal("A data frame with no columns.\n", new DataFrame().ToString());
        Assert.Equal("A data frame with no columns.\n", ReadOnlyDataFrame.Empty.ToString());
        Assert.Equal("trial: a data frame with no columns.\n", new DataFrame("trial").ToString());
        Assert.Equal(
            "a  b\n-  -\n\n0 rows and 2 columns.\n",
            DataFrame.Create(Series.Create<int>([], "a"), Series.Create<string>([], "b")).ToString());
        Assert.Equal("a\n-\n\n0 values.\n", Series.Create<int>([], "a").ToString());
    }

    [Fact]
    public void AColumnWithNoNameSaysSo()
    {
        Assert.Equal("(unnamed)\n---------\n        7\n\n1 value.\n", Series.Create([7]).ToString());
        Assert.Equal(
            "(unnamed)  b\n---------  -\n        7  8\n\n1 row and 2 columns.\n",
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create([7]), ReadOnlySeries.Create([8], name: "b")).ToString());
    }

    [Fact]
    public void AColumnWithValueLabelsShowsTheStoredValues()
    {
        var labels = new ValueLabelCollection<int> { { 1, "Yes" }, { 2, "No" } };
        var series = Series.Create([2, 1], "smokes", valueLabels: labels);

        Assert.True(series.HasValueLabels);
        Assert.Equal([["2"], ["1"]], Cells(Table(series)));
    }

    [Fact]
    public void AFormatterAppliesToValuesAndNotToTheWordsForMissingOnes()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty
                .With<double>((value, _) => RichContent.Create(new ParagraphBlock(RichText.Strong(value > 1 ? "high" : "low"))))
                .With<string>((_, _) => RichContent.Create(new ParagraphBlock("text"))),
        };

        Assert.Equal([["high", "text"], ["NaN", "NULL"]],
            Cells(Table(DataFrame.Create(Series.Create([1.5, double.NaN], "x"), Series.Create<string>(["a", null!], "s")), options)));
    }

    [Fact]
    public void AFrameWhoseColumnListChangedStillPrints()
    {
        var columns = new ListCollection<Series> { Series.Create([1, 2], "a"), Series.Create([3, 4], "b") };
        var frame = new DataFrame(columns);
        columns[1] = Series.Create([5], "short");

        Assert.Equal([["1", "5"], ["2", ""]], Cells(Table(frame)));
        Assert.Contains("short", frame.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void StatisticsShowEachNumber()
    {
        var statistics = new[] { 1, 2, 3, 4.123456789 }.Describe();
        var table = Table(statistics, new() { MaxDigits = null, MaxRows = 1 });

        // Each number reads back as the same one.
        Assert.Equal(
            [
                ("Count", statistics.Count),
                ("Mean", statistics.Mean),
                ("Standard deviation", statistics.StandardDeviation),
                ("Minimum", statistics.Minimum),
                ("Lower quartile", statistics.LowerQuartile),
                ("Median", statistics.Median),
                ("Upper quartile", statistics.UpperQuartile),
                ("Maximum", statistics.Maximum),
                ("Skewness", statistics.Skewness),
                ("Excess kurtosis", statistics.Kurtosis),
            ],
            Cells(table).Select(row => (row[0], double.Parse(row[1], CultureInfo.InvariantCulture))));
        Assert.Equal([CellAlignment.Start, CellAlignment.End], table.Columns.Select(column => column.Alignment));
        Assert.Null(table.RoundedDigits);
        Assert.Equal(6, Table(statistics).RoundedDigits);
        Assert.Equal(TextContentWriter.Render(statistics), SeriesValuePrintingTests.Printed(statistics, "de-DE"));
    }

    [Fact]
    public void AStatisticThatDoesNotExistIsNaN()
    {
        Assert.Equal(["1", "2", "NaN", "2", "2", "2", "2", "2", "NaN", "NaN"], Cells(Table(new[] { 2f }.Describe())).Select(row => row[1]));
    }

    [Fact]
    public void ContentNeedsOptions()
    {
        IContentSource[] sources =
        [
            new DataFrame(), Mixed(), Mixed().AsReadOnly(), Series.Create([1]), ReadOnlySeries.Create([1]), new[] { 1d }.Describe(),
        ];
        Assert.All(sources, source => Assert.Throws<ArgumentNullException>("options", () => source.ToContent(null!)));
    }

    /// <summary>Each format, and a terminal of each width from one that has room for a column to one that has room for them all.</summary>
    private static IEnumerable<(string Name, Func<object, ContentOptions, string> Render)> Formats()
    {
        yield return ("text", TextContentWriter.Render);
        yield return ("Markdown", (value, options) => MarkdownContentWriter.Render(value, options));
        yield return ("HTML", HtmlContentWriter.Render);
        foreach (var width in new[] { 5, 20, 30, 40, 50, 200 })
        {
            yield return ($"terminal {width}", (value, options) =>
            {
                using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
                using (var page = new ConsoleContentWriter(output, options) { Terminal = new() { Width = width } })
                {
                    page.Write(value);
                }

                return output.ToString();
            }
            );
        }
    }

    private static DataFrame Mixed() => new("trial")
    {
        Series.Create<NaFloat<double>>([1234567.891, NaFloat<double>.Na, 1 / 3d], "dose"),
        Series.Create([1.5, double.NaN, -0.25], "x"),
        Series.Create<string>(["north", null!, ""], "site"),
        Series.Create<NaValue<string>>(["low", NaValue<string>.Na, "high"], "group", new CategorySet<NaValue<string>>(["low", "high"])),
        Series.Create([s_day, s_day.AddDays(1), s_day.AddDays(2)], "day"),
        Series.Create<NaInt<DateTime64>>([new DateTime64(s_day), new DateTime64(s_day.AddHours(1.5)), NaInt<DateTime64>.Na], "time"),
        Series.Create([1.10m, 2.123456789m, 3m], "fee"),
    };

    private static TableBlock Table(IContentSource source, ContentOptions? options = null) =>
        Assert.IsType<TableBlock>(Assert.Single(source.ToContent(options ?? ContentOptions.Default).Blocks));

    private static string[][] Cells(TableBlock table) => [.. table.Rows.Select(row => row.Select(cell => cell.ToString()).ToArray())];

    private static string Cell(SeriesValue value, ContentOptions options) =>
        Cells(TableBlock.Create(options, [value], new ContentColumn<SeriesValue>("x", cell => cell.ToCell())))[0][0];

    /// <summary>A series that counts how many of its values are read.</summary>
    private sealed class CountingSeries(int length) : Series(SeriesDataType.Int32, typeof(int), length, "i")
    {
        public int Reads { get; private set; }

        public override bool HasValueLabels => false;

        public override SeriesValue GetValue(int index)
        {
            Reads++;
            return index;
        }

        protected override ReadOnlySeries CreateReadOnly() => throw new NotSupportedException();

        protected override IReadOnlyCategorySet GetReadOnlyCategorySet() => throw new NotSupportedException();

        protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection() => throw new NotSupportedException();
    }
}
