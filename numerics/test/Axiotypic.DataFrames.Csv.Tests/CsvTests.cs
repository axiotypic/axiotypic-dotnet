// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames.Import;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames.Csv;

public sealed class CsvTests
{
    private const string Attendance = """
        case,site,hours,fee,score
        001," A ",0,0.00,5
        002," B ",2,12.50,8
        006,A,oops,not-a-fee,9
        003,B,0,,6
        004,A,2,7.50,7
        005,A,,0.00,6
        """;

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task BadFieldsRejectOneWholeRowAndAcceptedRowsRoundTrip(string ending)
    {
        var ct = TestContext.Current.CancellationToken;
        var id = Col.Named<string>("case");
        var site = Col.Named<string>("site");
        var hours = Col.Named<double>("hours");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var score = Col.Named<double>("score");
        var levels = new CategorySet<string>([" A ", " B ", "B", "A", "unused"], ordered: true);
        var schema = FrameSchema.Create(id, site.WithCategories(levels.AsReadOnly()), hours.NullAs(double.NaN), fee, score);
        var options = CsvOptions.Invariant.WithMissingTokens(hours, "").WithMissingTokens(fee, "", "NA");
        using var input = Text(Attendance + ending);
        var strict = Assert.Throws<FrameImportException>(() => CsvFrames.ReadFrame(input, schema, options));
        Assert.Equal(2, strict.Issue.RecordIndex);
        Assert.Equal(4, strict.Issue.StartLine);
        Assert.Equal(2, strict.Issue.InputColumn);
        Assert.DoesNotContain("oops", strict.Message, StringComparison.Ordinal);
        input.Position = 0;
        var result = await CsvFrames.ReadWithReportAsync(input, schema, options, ct);
        Assert.True(input.CanRead);
        Assert.Equal(6, result.RecordCount);
        Assert.Equal(5, result.AcceptedCount);
        Assert.Equal(1, result.RejectedCount);
        Assert.Equal([0, 1, 3, 4, 5], result.SourceIndices);
        var missingFee = result.Frame.SelectRows(fee.Matches(value => !value.HasValue));
        Assert.Equal([3], missingFee.Apply(result.SourceIndices.ToArray()));
        Assert.Equal("003", result.Frame.TakeRows(missingFee).Column(id)[0]);
        Assert.Equal(2, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal(["hours", "fee"], result.Issues.Select(issue => issue.Column));
        Assert.Equal(typeof(NaValue<decimal>), result.Issues[1].ExpectedType);
        Assert.All(result.Issues, issue => Assert.Equal(4, issue.StartLine));
        using var output = new MemoryStream();
        await CsvFrames.WriteAsync(output, result.Frame, schema, options, ct);
        Assert.True(output.CanWrite);
        output.Position = 0;
        var roundTrip = await CsvFrames.ReadFrameAsync(output, schema, options, ct);
        var jsonOptions = DataFrameJsonSharedOptions.SourceGenerated;
        var json = JsonSerializer.Serialize(result.Frame, jsonOptions);
        var tagged = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, jsonOptions)!;
        foreach (var frame in new[] { result.Frame, roundTrip, tagged })
        {
            Assert.Equal(["001", "002", "003", "004", "005"], frame.Column(id).ToArray());
            var sites = Assert.IsType<ReadOnlySeries<string>>(frame[1]);
            Assert.True(sites.Categories.IsOrdered);
            Assert.Equal(levels.ToArray(), sites.Categories.ToArray());
            Assert.Equal([" A ", " B ", "B", "A", "A"], sites.ToArray());
            Assert.Equal([0.0, 2, 0, 2, double.NaN], frame.Column(hours).ToArray());
            Assert.Equal<NaValue<decimal>>([0m, 12.50m, NaValue<decimal>.Na, 7.50m, 0m], frame.Column(fee).ToArray());
            Assert.Equal(2, frame.Column(fee)[1].Value.Scale);
            Assert.Equal([5.0, 8, 6, 7, 6], frame.Column(score).ToArray());

            var clean = frame.WithColumn(site.Trim());
            var groups = clean.GroupByColumns(site);
            var summary = groups.Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit));
            Assert.Equal(["A", "B"], summary.Column(site).ToArray());
            Assert.Equal([3, 2], summary.Column<int>("count").ToArray());
            Assert.Equal([2, 2], summary.Column<int>("hours_present").ToArray());
            Assert.Equal([1.0, 1], summary.Column<double>("hours_mean").ToArray());
            var recorded = clean.DropMissing(fee).Column(fee).Select(value => value.Value).ToArray();
            Assert.Equal(5m, Series.Create(recorded).Mean());

            var durations = clean.Column(hours).ToArray();
            foreach (int row in groups.Members(1).Indices)
            {
                durations[row] = double.NaN;
            }

            var emptyB = clean.WithColumn(ReadOnlySeries.Create(durations, "hours")).GroupByColumns(site)
                .Summarize(Rows.Count(), hours.CountPresent(), hours.Mean(MissingValueHandling.Omit));
            Assert.Equal(["A", "B"], emptyB.Column(site).ToArray());
            Assert.Equal([3, 2], emptyB.Column<int>("count").ToArray());
            Assert.Equal([2, 0], emptyB.Column<int>("hours_present").ToArray());
            Assert.Equal([1.0, double.NaN], emptyB.Column<double>("hours_mean").ToArray());
        }
    }

    [Fact]
    public void ExactDecimalsHonorTheCultureAndNeverRoundIntoRange()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        var schema = FrameSchema.Create(fee);
        var settings = new CsvOptions { Delimiter = ';', Culture = CultureInfo.GetCultureInfo("fr-FR") }
            .WithMissingTokens(fee, "NA");
        using var input = Text("fee\n12,50\n1e-29\n10e-29\n1,0000000000000001\nNA\n"
            + "79228162514264337593543950335,0\n79228162514264337593543950336\n"
            + "-79228162514264337593543950335\n1.5\n0,00000000000000000000000000001\n1e+\n");
        var result = CsvFrames.ReadWithReport(input, schema, settings);
        Assert.Equal(3, result.CountsByReason[FrameImportReason.OutOfRange]);
        Assert.Equal(2, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal([0, 2, 3, 4, 5, 7], result.SourceIndices);
        using var output = new MemoryStream();
        CsvFrames.Write(output, result.Frame, schema, settings);
        Assert.Contains("12,50", Encoding.UTF8.GetString(output.ToArray()), StringComparison.Ordinal);
        output.Position = 0;
        var values = CsvFrames.ReadFrame(output, schema, settings).Column(fee);
        Assert.Equal<NaValue<decimal>>([12.50m, 1e-28m, 1.0000000000000001m, NaValue<decimal>.Na,
            decimal.MaxValue, decimal.MinValue], values.ToArray());
        Assert.Equal(2, values[0].Value.Scale);
    }

    // Many cultures write a minus sign as U+2212, and .NET still parses an ASCII hyphen for most of them.
    [Fact]
    public void DecimalAndRuntimeParsersAcceptTheSameMinusSignInEveryCulture()
    {
        var count = Col.Named<int>("count");
        var ratio = Col.Named<double>("ratio");
        var fee = Col.Named<decimal>("fee");
        var schema = FrameSchema.Create(count, ratio, fee);

        // The last culture has a sign from U+2212 even on a machine with no culture data.
        var cultures = CultureInfo.GetCultures(CultureTypes.AllCultures).ToList();
        var synthetic = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        synthetic.NumberFormat.NegativeSign = "\u2212";
        cultures.Add(synthetic);
        foreach (var culture in cultures)
        {
            var options = new CsvOptions { Delimiter = ';', Culture = culture };
            foreach (var sign in new[] { "-", culture.NumberFormat.NegativeSign })
            {
                var number = $"{sign}2e{sign}1";
                var expected = new List<string>();
                if (!int.TryParse($"{sign}1", NumberStyles.AllowLeadingSign, culture, out _))
                {
                    expected.Add("count");
                }

                if (!double.TryParse(number, NumberStyles.Float, culture, out _))
                {
                    expected.AddRange(["ratio", "fee"]);
                }

                using var input = Text($"count;ratio;fee\n{sign}1;{number};{number}\n");
                var result = CsvFrames.ReadWithReport(input, schema, options);
                Assert.Equal(expected, result.Issues.Select(issue => issue.Column));
                if (expected.Count == 0)
                {
                    Assert.Equal(-0.2m, result.Frame.Column(fee)[0]);
                }
            }
        }

        using var sample = Text("fee\n-2.5\n");
        var preview = CsvFrames.Preview(sample, 1, new CsvOptions { Culture = synthetic });
        Assert.Equal(typeof(decimal), preview.Columns[0].SuggestedType);
    }

    [Fact]
    public void ACollectionCastCannotChangeAPreview()
    {
        using var input = Text("a\n1\n");
        var columns = CsvFrames.Preview(input, 1).Columns;
        Assert.Throws<NotSupportedException>(() => ((ICollection)columns).SyncRoot);
        Assert.Throws<NotSupportedException>(() => ((IList)columns)[0] = null);
    }

    [Fact]
    public void WidthIsCheckedBeforeDefaultsAndPositionsReferToOriginalLines()
    {
        var n = Col.Named<int>("n");
        var schema = FrameSchema.Create(n.NullAs(-1), Col.Named<string>("id"));
        var options = CsvOptions.Invariant.WithMissingTokens(n, "");
        using var input = Text("id,n\r\n\"x\r\ny\",1\r\na\nb,2,3\r\"three\nlines\r!\",bad\nc,\n");
        var result = CsvFrames.ReadWithReport(input, schema, options);
        Assert.Equal([0, 4], result.SourceIndices);
        Assert.Equal([1, -1], result.Frame.Column(n).ToArray());
        Assert.Equal(2, result.CountsByReason[FrameImportReason.WrongFieldCount]);
        Assert.Equal(1, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal<long?>([4, 5, 6], result.Issues.Select(issue => issue.StartLine));
        Assert.Equal<int?>([1, 2, 1], result.Issues.Select(issue => issue.InputColumn));
    }

    private static MemoryStream Text(string text) => new(Encoding.UTF8.GetBytes(text));
}
