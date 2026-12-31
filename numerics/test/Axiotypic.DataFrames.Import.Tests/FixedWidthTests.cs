// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

public sealed class FixedWidthTests
{
    private static readonly ColumnRef<int> s_id = Col.Named<int>("id");
    private static readonly ColumnRef<NaInt<int>> s_age = Col.Named<NaInt<int>>("age");
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");

    // Positions 1 to 3, 5 to 6 and 7 to 8. Nothing covers position 4.
    private static readonly FixedWidthLayout s_layout =
        FixedWidthLayout.Create(8).Field(s_site, 7, 2).Field(s_id, 1, 3).Field(s_age, 5, 2, "99");

    private static MemoryStream Input(string text) => new(Encoding.UTF8.GetBytes(text));

    private static ReadOnlyDataFrame Read(string text, FixedWidthLayout? layout = null)
    {
        using var input = Input(text);
        return FixedWidthFrames.ReadFrame(input, layout ?? s_layout);
    }

    private static FrameImportException Fail(string text, FixedWidthLayout? layout = null) =>
        Assert.Throws<FrameImportException>(() => Read(text, layout));

    [Fact]
    public void ColumnsFollowTheLayoutAndSpacesArePadding()
    {
        var frame = Read("001x34A \n 2 x 5 B\n3  x99  \n");
        Assert.Equal(["site", "id", "age"], frame.Select(static column => column.Name));
        Assert.Equal([1, 2, 3], frame.Column(s_id).ToArray());
        Assert.Equal<NaInt<int>>([34, 5, NaInt<int>.Na], frame.Column(s_age).ToArray());
        Assert.Equal(["A", "B", ""], frame.Column(s_site).ToArray());
    }

    [Theory]
    [InlineData("001x34A \n002x35B \n")]
    [InlineData("001x34A \n002x35B ")]
    [InlineData("001x34A \r\n002x35B \r\n")]
    [InlineData("001x34A \r\n002x35B \n")]
    [InlineData("\uFEFF001x34A \n002x35B \n")]
    [InlineData("001x34A 002x35B ", false)]
    [InlineData("\uFEFF001x34A 002x35B ", false)]
    public async Task EveryKindOfLineEndingAndReadSizeGivesTheSameFrame(string text, bool hasLineEndings = true)
    {
        var token = TestContext.Current.CancellationToken;
        var layout = FixedWidthLayout.Create(8, hasLineEndings).Field(s_id, 1, 3).Field(s_age, 5, 2, "99");
        foreach (int size in (int[])[1, 2, 3, 7, 9, 100])
        {
            using var input = new SlowStream(Encoding.UTF8.GetBytes(text), size, token);
            var frame = await FixedWidthFrames.ReadFrameAsync(input, layout, token);
            Assert.Equal([1, 2], frame.Column(s_id).ToArray());
            Assert.Equal<NaInt<int>>([34, 35], frame.Column(s_age).ToArray());
            Assert.True(input.CanRead);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    public void AnEmptyFileGivesAnEmptyFrameWithItsColumns(string text)
    {
        var frame = Read(text);
        Assert.Equal(0, frame.RowCount);
        Assert.Equal(3, frame.Count);
    }

    [Fact]
    public void ALetterInANumberGivesTheRecordTheFieldAndThePosition()
    {
        var error = Fail("001x34A \n002x3oB \n");
        Assert.Equal("Record 1 starting on line 2, column 'age' at position 5 expected Axiotypic.Numerics.NaInt`1[System.Int32]. "
            + "Reason: InvalidFormat.", error.Message);
        Assert.Equal(1, error.Issue.RecordIndex);
        Assert.Equal(2, error.Issue.StartLine);
        Assert.Equal(5, error.Issue.Position);
        Assert.Equal("age", error.Issue.Column);
        Assert.Null(error.Issue.InputColumn);
        Assert.Equal("fixed-width", error.Issue.Source);
    }

    [Theory]
    [InlineData("001x34A \n002x3", 6, "age")]
    [InlineData("001x34A \n002x3\n", 6, "age")]
    [InlineData("001x34A \n002x34\r\n003x34A \n", 7, "site")]
    [InlineData("001x34A \n002x34B\n", 8, "site")]
    [InlineData("001x34A \n\n", 1, "id")]
    [InlineData("001x34A \n002x34A 9\n", 9, "")]
    [InlineData("001x34A \n002x34A \r", 9, "")]
    [InlineData("001x34A \n002x34A \r\r\n", 9, "")]
    public void ARecordOfTheWrongLengthSaysWhereItDiffers(string text, int position, string column)
    {
        var error = Fail(text);
        Assert.Equal(FrameImportReason.WrongRecordLength, error.Issue.Reason);
        Assert.Equal((1, 2L, position, column),
            (error.Issue.RecordIndex, error.Issue.StartLine, error.Issue.Position, error.Issue.Column));
        Assert.Equal($"Record 1 starting on line 2 does not have the length in the layout. The difference starts at position {position}.",
            error.Message);
    }

    [Fact]
    public void WithoutLineEndingsAShortenedFileAndALineEndingAreErrors()
    {
        var layout = FixedWidthLayout.Create(8, hasLineEndings: false).Field(s_id, 1, 3);
        var error = Fail("001x34A 002x3", layout);
        Assert.Equal((1, (long?)null, 6), (error.Issue.RecordIndex, error.Issue.StartLine, error.Issue.Position));

        // The second record would start with the line ending.
        error = Fail("001x34A \n002x34A \n", layout);
        Assert.Equal((FrameImportReason.WrongRecordLength, 1, 1), (error.Issue.Reason, error.Issue.RecordIndex, error.Issue.Position));
    }

    // One stray byte moves every later record, and "200" would still look like a valid number.
    [Theory]
    [InlineData("001\n002003004", 1, 1)]
    [InlineData("001\r\n002003004", 1, 1)]
    [InlineData("00100\n2003004", 1, 3)]
    [InlineData("00\n1002003004", 0, 3)]
    public async Task AReportStopsAtALineEndingThatTheLayoutDoesNotHave(string text, int record, int position)
    {
        var token = TestContext.Current.CancellationToken;
        var layout = FixedWidthLayout.Create(3, hasLineEndings: false).Field(s_id, 1, 3);
        using var input = Input(text);
        var error = Assert.Throws<FrameImportException>(() => FixedWidthFrames.ReadWithReport(input, layout));
        Assert.Equal((FrameImportReason.WrongRecordLength, record, position), (error.Issue.Reason, error.Issue.RecordIndex, error.Issue.Position));
        Assert.StartsWith($"Record {record} has a line ending at position {position}, but the layout says that the file has none.",
            error.Message, StringComparison.Ordinal);

        using var later = Input(text);
        var asynchronous = await Assert.ThrowsAsync<FrameImportException>(() => FixedWidthFrames.ReadWithReportAsync(later, layout, token));
        Assert.Equal(error.Message, asynchronous.Message);
    }

    [Fact]
    public void AReportKeepsTheRecordsBeforeALineEndingAtTheEndOfTheFile()
    {
        // Nothing follows the line ending, so no record can start in the wrong place.
        using var input = Input("001002003004\r\n");
        var result = FixedWidthFrames.ReadWithReport(input, FixedWidthLayout.Create(3, hasLineEndings: false).Field(s_id, 1, 3));
        Assert.Equal([1, 2, 3, 4], result.Frame.Column(s_id).ToArray());
        Assert.Equal((4, 3), (Assert.Single(result.Issues).RecordIndex, result.Issues[0].Position!.Value));
    }

    [Fact]
    public void AFileWithoutLineEndingsIsNotReadAsLines()
    {
        var error = Fail(string.Concat(Enumerable.Repeat("001x34A ", 50_000)));
        Assert.Equal((FrameImportReason.WrongRecordLength, 0, 9), (error.Issue.Reason, error.Issue.RecordIndex, error.Issue.Position));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(65_525)]
    [InlineData(65_526)]
    [InlineData(65_527)]
    [InlineData(65_528)]
    [InlineData(400_000)]
    public void AReportSkipsBadRecordsAndKeepsCounting(int extra)
    {
        string text = $"001x34A \nxx2x35B \n003{new string('y', extra + 5)}\r\n004x3\n005x!!B \n006x99C \n00";
        using var input = Input(text);
        var result = FixedWidthFrames.ReadWithReport(input, s_layout);
        Assert.Equal([1, 6], result.Frame.Column(s_id).ToArray());
        Assert.Equal([0, 5], result.SourceIndices);
        Assert.Equal(7, result.RecordCount);
        Assert.Equal(3, result.CountsByReason[FrameImportReason.WrongRecordLength]);
        Assert.Equal(2, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal([(1, 1), (2, 9), (3, 6), (4, 5), (6, 3)],
            result.Issues.Select(static issue => (issue.RecordIndex, issue.Position!.Value)));
        Assert.Equal([2L, 3, 4, 5, 7], result.Issues.Select(static issue => issue.StartLine!.Value));
    }

    [Fact]
    public void ProblemsInOneRecordComeInTheOrderOfTheFile()
    {
        using var input = Input("a01xb4A \n");
        var result = FixedWidthFrames.ReadWithReport(input, s_layout);
        Assert.Equal(["id", "age"], result.Issues.Select(static issue => issue.Column));
        Assert.Equal(1, result.RejectedCount);
    }

    [Fact]
    public void ABlankFieldIsAnErrorUnlessTheLayoutSaysThatItIsMissing()
    {
        Assert.Equal(FrameImportReason.InvalidFormat, Fail("001x  A \n").Issue.Reason);
        var layout = FixedWidthLayout.Create(8).Field(s_age, 5, 2, "99", "");
        Assert.True(Read("001x  A \n", layout).Column(s_age)[0].IsNa);
        layout = FixedWidthLayout.Create(8).Field(s_age, 5, 2, " ");
        Assert.True(Read("001x  A \n", layout).Column(s_age)[0].IsNa);
    }

    [Fact]
    public void AMissingTextNeedsAColumnThatCanHoldAMissingValue()
    {
        var layout = FixedWidthLayout.Create(3).Field(s_id, 1, 3, "999");
        Assert.Equal(FrameImportReason.Missing, Fail("999\n", layout).Issue.Reason);
        layout = FixedWidthLayout.Create(3).Field(s_id.NullAs(-1), 1, 3, "999");
        Assert.Equal([-1, 99], Read("999\n 99\n", layout).Column(s_id).ToArray());
    }

    [Fact]
    public void AFieldCanConvertItsTextAndHaveCategories()
    {
        var born = Col.Named<DateOnly>("born");
        var year = Col.Named<int>("year");
        var weight = Col.Named<double>("weight");
        var sex = Col.Named<string>("sex");
        var levels = ReadOnlyCategorySet.CreateOrdered("F", "M");
        var layout = FixedWidthLayout.Create(13)
            .Field(born.Import().ConvertFrom<string>(text => DateOnly.ParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture)), 1, 8)
            .OverlappingField(year, 1, 4)

            // The document says that the last digit is a decimal, and the file has no point.
            .Field(weight.Import().ConvertFrom<int>(tenths => tenths / 10.0), 9, 4)
            .Field(sex.WithCategories(levels), 13, 1);
        var frame = Read("202402290034F\n202312310102M\n", layout);
        Assert.Equal([new(2024, 2, 29), new(2023, 12, 31)], frame.Column(born).ToArray());
        Assert.Equal([2024, 2023], frame.Column(year).ToArray());
        Assert.Equal([3.4, 10.2], frame.Column(weight).ToArray());
        Assert.Equal(["F", "M"], frame.Column(sex).ToArray());

        var error = Fail("202402300034F\n", layout);
        Assert.Equal(("born", FrameImportReason.InvalidFormat), (error.Issue.Column, error.Issue.Reason));
        error = Fail("202402290034X\n", layout);
        Assert.Equal((13, FrameImportReason.UnknownCategory), (error.Issue.Position, error.Issue.Reason));
    }

    [Fact]
    public void PositionsCountBytesAndCannotSplitALetter()
    {
        var layout = FixedWidthLayout.Create(6).Field(s_site, 1, 4).Field(s_age, 5, 2);
        Assert.Equal("Zoë", Read("Zoë34\n", layout).Column(s_site)[0]);
        var split = FixedWidthLayout.Create(6).Field(s_site, 1, 3);
        Assert.Equal(FrameImportReason.InvalidFormat, Fail("Zoë34\n", split).Issue.Reason);
    }

    [Fact]
    public async Task BatchesSpanTheFileAndKeepTheirValues()
    {
        var token = TestContext.Current.CancellationToken;
        string text = string.Concat(Enumerable.Range(1, 25).Select(static i => $"{i:000}x{i:00}A \n"));
        foreach (int size in (int[])[1, 7, 25, 1000])
        {
            using var input = Input(text);
            var batches = await FixedWidthFrames.ReadBatchesAsync(input, s_layout, size, token).ToArrayAsync(token);
            Assert.Equal((25 + size - 1) / size, batches.Length);
            Assert.All(batches[..^1], batch => Assert.Equal(size, batch.RowCount));
            Assert.Equal(Enumerable.Range(1, 25), batches.SelectMany(static batch => batch.Column(s_id).ToArray()));
        }
    }

    [Fact]
    public async Task ABadRecordDiscardsTheUnfinishedBatchAndGivesItsPlaceInTheFile()
    {
        var token = TestContext.Current.CancellationToken;
        using var input = Input("001x34A \n002x34A \n003x34A \n00?x34A \n");
        await using var batches = FixedWidthFrames.ReadBatchesAsync(input, s_layout, 2, token).GetAsyncEnumerator(token);
        Assert.True(await batches.MoveNextAsync());
        var first = batches.Current;
        var error = await Assert.ThrowsAsync<FrameImportException>(() => batches.MoveNextAsync().AsTask());
        Assert.Equal((3, 4L, 1), (error.Issue.RecordIndex, error.Issue.StartLine, error.Issue.Position));
        Assert.Equal([1, 2], first.Column(s_id).ToArray());
    }

    [Fact]
    public async Task TheLimitsOfAnImportApply()
    {
        var token = TestContext.Current.CancellationToken;
        const string text = "001x34AB\n002x34A \n003x34A \n";
        using var input = Input(text);
        Assert.Throws<InvalidOperationException>(() => FixedWidthFrames.ReadFrame(input, s_layout, new() { MaxRows = 2 }));
        input.Position = 0;
        Assert.Equal(3, FixedWidthFrames.ReadFrame(input, s_layout, new() { MaxRows = 3 }).RowCount);
        input.Position = 0;
        Assert.Throws<ArgumentException>(() => FixedWidthFrames.ReadFrame(input, s_layout, new() { MaxColumns = 2 }));
        input.Position = 0;
        var error = Assert.Throws<FrameImportException>(
            () => FixedWidthFrames.ReadFrame(input, s_layout, new() { MaxFieldLength = 1, Source = "births" }));
        Assert.Equal(("births", FrameImportReason.FieldTooLong, 7), (error.Issue.Source, error.Issue.Reason, error.Issue.Position));

        input.Position = 0;
        var batches = FixedWidthFrames.ReadBatchesAsync(input, s_layout, 1, new() { MaxRows = 2 }, token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => batches.ToArrayAsync(token).AsTask());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("batchSize",
            () => FixedWidthFrames.ReadBatchesAsync(input, s_layout, 0, token).ToArrayAsync(token).AsTask());
    }

    [Fact]
    public async Task CancelingStopsTheReadWithoutAFrame()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var input = new SlowStream(Encoding.UTF8.GetBytes("001x34A \n002x34A \n"), 9, stop.Token);
        await using var batches = FixedWidthFrames.ReadBatchesAsync(input, s_layout, 1, stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await batches.MoveNextAsync());
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => batches.MoveNextAsync().AsTask());
        Assert.True(input.CanRead);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FixedWidthFrames.ReadFrameAsync(input, s_layout, stop.Token));
    }

    // Returns at most a few bytes for each read, as a network can.
    private sealed class SlowStream(byte[] bytes, int size, CancellationToken expected) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Assert.Equal(expected, cancellationToken);
            return base.ReadAsync(buffer[..Math.Min(size, buffer.Length)], cancellationToken);
        }
    }
}
