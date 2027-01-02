// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames.Import;

public sealed class RecordTests
{
    private sealed record Attendance(string Id, string Site, double? Hours, decimal? Fee, double Score);

    [Fact]
    public async Task AOnePassSequenceAndAReaderProduceTheSameTypedColumns()
    {
        var id = Col.Named<string>("case");
        var site = Col.Named<string>("site");
        var hours = Col.Named<double>("hours");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var score = Col.Named<double>("score");
        var schema = FrameSchema.Create(id, site, hours.NullAs(double.NaN), fee, score);
        var mapping = FrameRows.For<Attendance>()
            .Column(id, row => row.Id)
            .Column(site, row => row.Site)
            .NullableColumn(hours.NullAs(double.NaN), row => row.Hours)
            .Column(fee, row => row.Fee is { } amount ? amount : NaValue<decimal>.Na)
            .Column(score, row => row.Score);
        Attendance[] rows = [
            new("001", " A ", 0, 0.00m, 5),
            new("002", " B ", 2, 12.50m, 8),
            new("003", "B", 0, null, 6),
            new("004", "A", 2, 7.50m, 7),
            new("005", "A", null, 0.00m, 6),
        ];

        int passes = 0;
        IEnumerable<Attendance> Once()
        {
            Assert.Equal(1, ++passes);
            foreach (var row in rows)
            {
                yield return row;
            }
        }

        using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
        table.Columns.Add("fee", typeof(decimal));
        table.Columns.Add("site", typeof(string));
        table.Columns.Add("case", typeof(string));
        table.Columns.Add("score", typeof(double));
        table.Columns.Add("hours", typeof(double));
        foreach (var row in rows)
        {
            table.Rows.Add(row.Fee, row.Site, row.Id, row.Score, row.Hours);
        }

        using var reader = table.CreateDataReader();
        var fromReader = await reader.ReadFrameAsync(schema, TestContext.Current.CancellationToken);
        var fromRecords = mapping.Read(Once());
        var fromAsync = await mapping.ReadAsync(rows.ToAsyncEnumerable(), TestContext.Current.CancellationToken);
        table.Clear();
        rows[0] = rows[1];
        Assert.False(reader.IsClosed);
        foreach (var frame in new[] { fromRecords, fromAsync, fromReader })
        {
            Assert.Equal(5, frame.RowCount);
            Assert.Equal(schema.Fields.Select(field => field.Name), frame.Select(column => column.Name));
            var bound = frame.Bind(schema);
            Assert.Equal(["001", "002", "003", "004", "005"], bound.Column(id).ToArray());
            Assert.Equal([" A ", " B ", "B", "A", "A"], bound.Column(site).ToArray());
            Assert.Equal([0, 2, 0, 2, double.NaN], bound.Column(hours).ToArray());
            Assert.Equal<NaValue<decimal>>([0m, 12.50m, NaValue<decimal>.Na, 7.50m, 0m], bound.Column(fee).ToArray());
            Assert.Equal([5.0, 8, 6, 7, 6], bound.Column(score).ToArray());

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
    public async Task RejectionsCountFieldsAndNeverAppendPartOfARecord()
    {
        var levels = new CategorySet<string>(["b", "a", "unused"], ordered: true);
        var site = Col.Named<string>("site").WithCategories(levels.AsReadOnly());
        levels.Add("z");
        var number = Col.Named<int>("number").Import().ConvertFrom<string>(s => int.Parse(s, CultureInfo.InvariantCulture));
        int calls = 0;
        var mapping = FrameRows.For<(string Site, string Value)>()
            .Column(site, row => row.Site)
            .Column(number, row => { calls++; return row.Value; });
        (string, string)[] rows = [("a", "1"), ("z", "secret"), ("z", "3"), ("b", "4"), ("a", "99999999999")];
        var options = new FrameImportOptions { MaxIssues = 2, Source = "visits" };
        var result = await mapping.ReadWithReportAsync(rows.ToAsyncEnumerable(), options, TestContext.Current.CancellationToken);

        Assert.Equal(5, calls);
        Assert.Equal(5, result.RecordCount);
        Assert.Equal(3, result.RejectedCount);
        Assert.Equal(2, result.AcceptedCount);
        Assert.Equal([0, 3], result.SourceIndices);
        Assert.Equal([1, 4], result.Frame.Column<int>("number").ToArray());
        var output = Assert.IsType<ReadOnlySeries<string>>(result.Frame[0]);
        Assert.Equal(["a", "b"], output.ToArray());
        Assert.True(output.Categories.IsOrdered);
        Assert.Equal(["b", "a", "unused"], output.Categories.ToArray());
        Assert.Equal(2, result.CountsByReason[FrameImportReason.UnknownCategory]);
        Assert.Equal(1, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal(1, result.CountsByReason[FrameImportReason.OutOfRange]);
        Assert.True(result.IssuesTruncated);
        Assert.Equal(2, result.Issues.Count);
        Assert.Equal("visits", result.Issues[1].Source);
        Assert.Equal(1, result.Issues[1].RecordIndex);
        Assert.Null(result.Issues[1].InputColumn);
        Assert.Equal(typeof(int), result.Issues[1].ExpectedType);
        Assert.Equal("number", result.Issues[1].Column);
        Assert.Equal(FrameImportReason.InvalidFormat, result.Issues[1].Reason);
        Assert.Equal(0, mapping.Read([]).RowCount);
        Assert.Equal(1, mapping.Read([("b", "9")]).RowCount);
        Assert.Equal(4, result.Frame.Column<int>("number")[1]);
    }

    [Fact]
    public void AllowMissingUsesTheDestinationTypeOfAnImportField()
    {
        var count = Col.Named<int>("count").Import().ConvertFrom<string>(s => int.Parse(s, CultureInfo.InvariantCulture));
        var site = Col.Named<string>("site").WithCategories(ReadOnlyCategorySet.CreateOrdered("A", "B"));
        var schema = FrameSchema.Create(count, site);
        var records = FrameRows.For<string>().Column(count, s => s).Column(site, _ => "A");
        var frame = records.Read(["3"]);

        var optional = frame.WithColumn(schema.Fields[0].AllowMissing()).WithColumn(site.AllowMissing());
        Assert.Equal<NaInt<int>>([3], optional.Column<NaInt<int>>("count"));
        var sites = Assert.IsType<ReadOnlySeries<NaValue<string>>>(optional["site"]);
        Assert.Equal("A", sites[0].Value);
        Assert.True(sites.IsOrdinal);
        Assert.Equal("B", sites.Categories[1].Value);
        Assert.Throws<OverflowException>(() => records.Read(["2147483647"]).WithColumn(count.AllowMissing()));
    }

    [Fact]
    public void AllowMissingKeepsImportedColumnsThatAlreadyAcceptMissingValues()
    {
        var code = Col.Named<NaInt<int>>("code").From(0);
        var score = Col.Named<double>("score").NullAs(double.NaN);
        var frame = FrameRows.For<int?>()
            .Column(code, n => n is { } value ? value : NaInt<int>.Na)
            .NullableColumn(score, n => n)
            .Read([1, null]);

        var copy = frame.WithColumn(code.AllowMissing()).WithColumn(score.AllowMissing());
        Assert.Equal<NaInt<int>>([1, NaInt<int>.Na], copy.Column<NaInt<int>>("code"));
        Assert.Equal([1d, double.NaN], copy.Column<double>("score").ToArray());
    }

    [Fact]
    public void ACheckedConverterRejectsOnlyTheRecordWithTheReservedShort()
    {
        var count = Col.Named<NaInt<short>>("count");
        var field = count.Import().ConvertFrom<int>(n => checked((short)n));
        var mapping = FrameRows.For<int>().Column(field, n => n);

        var result = mapping.ReadWithReport([32766, 32767, -32768]);

        Assert.Equal<NaInt<short>>([(short)32766, short.MinValue], result.Frame.Column(count));
        Assert.Equal([0, 2], result.SourceIndices);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(1, issue.RecordIndex);
        Assert.Equal(FrameImportReason.OutOfRange, issue.Reason);
    }

    [Fact]
    public void ConvertingTheReservedIntegerInASelectorStopsTheRead()
    {
        var count = Col.Named<NaInt<int>>("count");
        var mapping = FrameRows.For<int>().Column(count, n => n);

        Assert.Throws<ArgumentOutOfRangeException>(() => mapping.ReadWithReport([1, int.MaxValue, 2]));
    }

    [Fact]
    public void OnlyANaIntColumnReportsAnInvalidDayInAConverterAsOutOfRange()
    {
        static DateOnly InFebruary(int day) => new(2024, 2, day);
        var date = Col.Named<NaValue<DateOnly>>("date").Import().ConvertFrom<int>(day => InFebruary(day));
        var dayOfYear = Col.Named<NaInt<int>>("day").Import().ConvertFrom<int>(day => InFebruary(day).DayOfYear);
        var dates = FrameRows.For<int>().Column(date, day => day);
        var days = FrameRows.For<int>().Column(dayOfYear, day => day);

        Assert.Throws<ArgumentOutOfRangeException>(() => dates.ReadWithReport([30]));
        var result = days.ReadWithReport([30]);
        Assert.Equal(FrameImportReason.OutOfRange, Assert.Single(result.Issues).Reason);
    }

    [Fact]
    public void SelectorAndSourceFailuresPropagateAndDisposeEvenWhenReporting()
    {
        int disposed = 0;
        var failure = new FormatException();
        IEnumerable<int> Source()
        {
            try
            {
                yield return 1;
                yield return 2;
                throw new IOException();
            }
            finally
            {
                disposed++;
            }
        }

        var id = Col.Named<int>("id");
        var throwing = FrameRows.For<int>().Column(id, i => i == 2 ? throw failure : i);
        Assert.Same(failure, Assert.Throws<FormatException>(() => throwing.ReadWithReport(Source())));
        Assert.Equal(1, disposed);
        Assert.Throws<IOException>(() => FrameRows.For<int>().Column(id, i => i).ReadWithReport(Source()));
        Assert.Equal(2, disposed);
    }

    [Fact]
    public async Task CleanupCannotHideASelectorFailure()
    {
        var token = TestContext.Current.CancellationToken;
        var failure = new FormatException();
        var cleanup = new IOException();
        int disposals = 0;
        IEnumerable<int> Source()
        {
            try
            {
                yield return 1;
                yield return 2;
            }
            finally
            {
                DisposeRows();
            }
        }

        void DisposeRows()
        {
            disposals++;
            throw cleanup;
        }

        var id = Col.Named<int>("id");
        var mapping = FrameRows.For<int>().Column(id, i => i == 2 ? throw failure : i);
        Assert.Same(failure, Assert.Throws<FormatException>(() => mapping.ReadWithReport(Source())));
        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() =>
            mapping.ReadAsync(Source().ToAsyncEnumerable(), token)));
        var batches = mapping.ReadBatchesAsync(Source().ToAsyncEnumerable(), 1, token);
        await using var iterator = batches.GetAsyncEnumerator(token);
        Assert.True(await iterator.MoveNextAsync());
        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => iterator.MoveNextAsync().AsTask()));
        Assert.Equal(3, disposals);

        // Disposing after a full batch is a normal early stop. The cleanup error must reach the caller.
        var first = batches.GetAsyncEnumerator(token);
        Assert.True(await first.MoveNextAsync());
        Assert.Same(cleanup, await Assert.ThrowsAsync<IOException>(() => first.DisposeAsync().AsTask()));
        Assert.Equal(4, disposals);
    }

    [Fact]
    public async Task CancellationStopsEnumerationEvenWhenTheSourceIgnoresTheToken()
    {
        int attempts = 0;
        bool disposed = false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        async IAsyncEnumerable<int> Source([EnumeratorCancellation] CancellationToken token = default)
        {
            attempts++;
            try
            {
                yield return 1;
                await cts.CancelAsync().ConfigureAwait(false);
                Assert.True(token.IsCancellationRequested);
                yield return 2;
            }
            finally
            {
                disposed = true;
            }
        }

        int calls = 0;
        var mapping = FrameRows.For<int>().Column(Col.Named<int>("id"), i => { calls++; return i; });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mapping.ReadWithReportAsync(Source(TestContext.Current.CancellationToken), cts.Token));
        Assert.True(disposed);
        Assert.Equal(1, calls);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mapping.ReadAsync(Source(TestContext.Current.CancellationToken), cts.Token));
        Assert.Equal(1, attempts);
    }

    [Fact]
    public void LimitsIncludeRejectedRowsAndCheckBothSidesOfConversion()
    {
        int calls = 0;
        var field = Col.Named<string>("s").Import().ConvertFrom<string>(s => { calls++; return s + "!"; });
        var mapping = FrameRows.For<string>().Column(field, s => s);
        var options = new FrameImportOptions { MaxFieldLength = 2, MaxRows = 3, MaxIssues = 0 };
        var result = mapping.ReadWithReport(["abc", "a", "ab"], options);
        Assert.Equal(2, calls);
        Assert.Equal(2, result.CountsByReason[FrameImportReason.FieldTooLong]);
        Assert.Empty(result.Issues);
        Assert.True(result.IssuesTruncated);
        Assert.Equal([1], result.SourceIndices);
        Assert.Equal("a!", result.Frame.Column<string>("s")[0]);
        Assert.Throws<InvalidOperationException>(() => mapping.ReadWithReport(["abc", "a", "ab", "d"], options));
        Assert.Throws<ArgumentException>(() => mapping.Column(Col.Named<int>("s"), s => s.Length));
        Assert.Throws<ArgumentException>(() => FrameRows.For<string>().Read([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => mapping.Read([], new() { MaxIssues = -1 }));
        Assert.Throws<ArgumentException>(() => mapping.Column(Col.Named<int>("n"), s => s.Length).Read([], new() { MaxColumns = 1 }));
    }

    [Fact]
    public void GrowthAndFreezingHandleExactLimitsAndNoAcceptedRows()
    {
        var mapping = FrameRows.For<int?>().NullableColumn(Col.Named<int>("n").Import(), i => i);
        var rows = Enumerable.Range(0, 1025).Select(i => (int?)i);
        var frame = mapping.Read(rows, new() { MaxRows = 1025 });
        Assert.Equal(Enumerable.Range(0, 1025), frame.Column<int>("n").ToArray());
        var none = mapping.ReadWithReport([null, null], new() { MaxIssues = 2 });
        Assert.False(none.IssuesTruncated);
        Assert.Empty(none.SourceIndices);
        Assert.Equal(2, none.RejectedCount);
        Assert.Empty(none.Frame.Column<int>("n").ToArray());
    }

    [Fact]
    public void NullTextUsesTheFieldRuleWithoutChangingEmptyTextOrLiteralNa()
    {
        var name = Col.Named<string>("name");
        string?[] rows = [null, "", "NA"];
        var required = FrameRows.For<string?>().Column(name, text => text).ReadWithReport(rows);
        Assert.Equal(FrameImportReason.Missing, Assert.Single(required.Issues).Reason);
        Assert.Equal([1, 2], required.SourceIndices);
        var optional = FrameRows.For<string?>().Column(name.NullAs("unknown"), text => text).Read(rows);
        Assert.Equal(["unknown", "", "NA"], optional.Column(name).ToArray());
    }

    [Fact]
    public async Task AsyncSelectorFailureDisposesTheEnumeratorAndReturnsNoPrefix()
    {
        bool disposed = false;
        var failure = new OverflowException();
        async IAsyncEnumerable<int> Source()
        {
            try
            {
                yield return 1;
                await Task.Yield();
                yield return 2;
            }
            finally
            {
                disposed = true;
            }
        }

        var mapping = FrameRows.For<int>().Column(Col.Named<int>("id"), i => i == 2 ? throw failure : i);
        var thrown = await Assert.ThrowsAsync<OverflowException>(() =>
            mapping.ReadWithReportAsync(Source(), TestContext.Current.CancellationToken));
        Assert.Same(failure, thrown);
        Assert.True(disposed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationWithinARecordStopsBeforeAnotherCallback(bool inSelector)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int conversions = 0;
        int laterSelectors = 0;
        var first = Col.Named<int>("first").Import().ConvertFrom<int>(value =>
        {
            conversions++;
            cts.Cancel();
            return value;
        });
        var mapping = FrameRows.For<int>()
            .Column(first, value =>
            {
                if (inSelector)
                {
                    cts.Cancel();
                }

                return value;
            })
            .Column(Col.Named<int>("second"), value => { laterSelectors++; return value; });

        var rows = Enumerable.Repeat(1, 1).ToAsyncEnumerable();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mapping.ReadAsync(rows, cts.Token));
        Assert.Equal(inSelector ? 0 : 1, conversions);
        Assert.Equal(0, laterSelectors);
    }
}
