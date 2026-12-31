// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

public sealed class ReaderTests
{
    [Fact]
    public async Task SequentialReadsUseTypedGettersInSourceOrderAndReturnSchemaOrder()
    {
        var token = TestContext.Current.CancellationToken;
        using var reader = new SequentialReader(
            [("x", typeof(int)), ("unused", typeof(Guid)), ("x", typeof(string)), ("cost", typeof(decimal))],
            [0, null, "", decimal.MaxValue],
            [null, null, "NA", null],
            [NaInt<int>.Sentinel, null, "bad", 7m],
            [1, null, " ", decimal.MinValue])
        { ExpectedToken = token };
        var fee = Col.Named<NaValue<decimal>>("fee");
        var label = Col.Named<string>("label");
        var id = Col.Named<NaInt<int>>("id");
        var schema = FrameSchema.Create(fee.From("cost"), label.From(2), id.From(0));
        var result = await reader.ReadWithReportAsync(schema, token);
        Assert.Equal(3, reader.TypeCalls);
        Assert.Equal(5, reader.ReadCalls);
        Assert.False(reader.IsClosed);
        Assert.Equal([0, 1, 3], result.SourceIndices);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(2, issue.RecordIndex);
        Assert.Equal(0, issue.InputColumn);
        Assert.Equal("id", issue.Column);
        Assert.Equal(FrameImportReason.OutOfRange, issue.Reason);
        Assert.Equal("fee", result.Frame[0].Name);
        Assert.Equal("label", result.Frame[1].Name);
        Assert.Equal("id", result.Frame[2].Name);
        Assert.Equal<NaValue<decimal>>([decimal.MaxValue, NaValue<decimal>.Na, decimal.MinValue], result.Frame.Column(fee).ToArray());
        Assert.Equal(["", "NA", " "], result.Frame.Column(label).ToArray());
        Assert.Equal<NaInt<int>>([0, NaInt<int>.Na, 1], result.Frame.Column(id).ToArray());
    }

    [Fact]
    public void BindFailsBeforeReadingForMissingAmbiguousOrIncompatibleColumns()
    {
        using var reader = new SequentialReader([("x", typeof(string)), ("x", typeof(int)), ("N", typeof(long))]);
        var id = Col.Named<int>("x");
        var n = Col.Named<int>("n");
        var duplicate = Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(id)));
        Assert.Contains("0 and 1", duplicate.Message, StringComparison.Ordinal);
        var missing = Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(n.From("other"))));
        Assert.Contains("other", missing.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => reader.ReadFrame(FrameSchema.Create(n.From("N"))));
        var outside = Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(n.From(3))));
        Assert.Contains("ordinal 3", outside.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => reader.ReadFrame(FrameSchema.Create(n.From(1), id.From(1))));
        Assert.Throws<ArgumentException>(() => reader.ReadFrame(FrameSchema.Create(id.From(1)), new() { MaxColumns = 2 }));
        Assert.Equal(0, reader.ReadCalls);
        Assert.False(reader.IsClosed);
        Assert.Equal(0, reader.ReadFrame(FrameSchema.Create(n.From(1))).RowCount);
    }

    [Fact]
    public void TheCallerCanAdvanceFromAnEmptyResultToTheNextResult()
    {
        using var first = new DataTable { Locale = CultureInfo.InvariantCulture };
        first.Columns.Add("x", typeof(string));
        using var second = first.Clone();
        second.Rows.Add("other");
        using var reader = new DataTableReader([first, second]);
        var schema = FrameSchema.Create(Col.Named<string>("x"));
        var empty = reader.ReadFrame(schema);
        Assert.Empty(empty.Column<string>("x").ToArray());
        Assert.True(reader.NextResult());
        Assert.Equal("other", reader.ReadFrame(schema).Column<string>("x")[0]);
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public void AReaderCanSupplyDatesAndDatabaseNullsWithoutAConverter()
    {
        var first = Col.Named<DateOnly>("first");
        var last = Col.Named<NaValue<DateOnly>>("last");
        var leapDay = new DateOnly(2024, 2, 29);
        using var reader = new SequentialReader([("first", typeof(DateOnly)), ("last", typeof(DateOnly))],
            [DateOnly.MinValue, leapDay], [leapDay, null], [DateOnly.MaxValue, DateOnly.MinValue]);

        var frame = reader.ReadFrame(FrameSchema.Create(first, last));

        Assert.Equal([DateOnly.MinValue, leapDay, DateOnly.MaxValue], frame.Column(first).ToArray());
        Assert.Equal<NaValue<DateOnly>>([leapDay, default, DateOnly.MinValue], frame.Column(last).ToArray());
    }

    [Fact]
    public void DroppingTheTimeRequiresAnExplicitConversionBeforeReading()
    {
        using var reader = new SequentialReader([("visit", typeof(DateTime))], [new DateTime(2024, 2, 29, 15, 30, 0)]);
        var visit = Col.Named<DateOnly>("visit");
        Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(visit)));
        Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(Col.Named<NaValue<DateOnly>>("visit"))));
        Assert.Equal(0, reader.ReadCalls);

        var field = visit.Import().ConvertFrom<DateTime>(DateOnly.FromDateTime);
        Assert.Equal(new DateOnly(2024, 2, 29), reader.ReadFrame(FrameSchema.Create(field)).Column(visit)[0]);
    }

    [Fact]
    public void EverySupportedTypeCanBindAndFreezeEvenWithoutData()
    {
        foreach (var kind in Enum.GetValues<SeriesDataType>())
        {
            var type = Series.GetType(kind);
            using var reader = new SequentialReader([("x", type)]);
            var schema = FrameSchema.Create(new Field("x", type));
            Assert.Equal(type, reader.ReadFrame(schema)[0].ItemType);
        }
    }

    [Fact]
    public async Task StrictAndBatchedReadsReportThePositionOfTheReservedInteger()
    {
        var token = TestContext.Current.CancellationToken;
        var count = Col.Named<NaInt<short>>("count");
        var schema = FrameSchema.Create(count.Import().ConvertFrom<int>(n => checked((short)n)));
        using var reader = new SequentialReader([("count", typeof(int))], [1], [32767], [2]);
        var strict = Assert.Throws<FrameImportException>(() => reader.ReadFrame(schema));

        using var source = new SequentialReader([("count", typeof(int))], [1], [32767], [2]) { ExpectedToken = token };
        await using var batches = source.ReadBatchesAsync(schema, 1, token).GetAsyncEnumerator(token);
        Assert.True(await batches.MoveNextAsync());
        var batched = await Assert.ThrowsAsync<FrameImportException>(() => batches.MoveNextAsync().AsTask());

        foreach (var failure in new[] { strict, batched })
        {
            Assert.Equal(1, failure.Issue.RecordIndex);
            Assert.Equal(0, failure.Issue.InputColumn);
            Assert.Equal("count", failure.Issue.Column);
            Assert.Equal(FrameImportReason.OutOfRange, failure.Issue.Reason);
        }
    }

    [Fact]
    public void NullSkipsTheConverterAndStrictErrorsOmitTheRawFieldAndException()
    {
        using var reader = new SequentialReader([("source", typeof(string))], [null], ["sensitive"]);
        int calls = 0;
        var field = Col.Named<int>("n").From("source").NullAs(0).ConvertFrom<string>(s =>
        {
            calls++;
            throw new FormatException(s);
        });
        var error = Assert.Throws<FrameImportException>(() => reader.ReadFrame(FrameSchema.Create(field)));
        Assert.Equal(1, calls);
        Assert.Equal(1, error.Issue.RecordIndex);
        Assert.Equal(FrameImportReason.InvalidFormat, error.Issue.Reason);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain("sensitive", error.Message, StringComparison.Ordinal);
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public async Task CancellationBeforeDuringAndAtEndOfReadLeavesTheReaderOpen()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var schema = FrameSchema.Create(Col.Named<int>("n"));
        using var reader = new SequentialReader([("n", typeof(int))], [1], [2])
        {
            ExpectedToken = cts.Token,
            OnValue = cts.Cancel,
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadWithReportAsync(schema, cts.Token));
        Assert.Equal(1, reader.ReadCalls);
        Assert.False(reader.IsClosed);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadFrameAsync(schema, cts.Token));
        Assert.Equal(1, reader.ReadCalls);

        using var end = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var empty = new SequentialReader([("n", typeof(int))]) { ExpectedToken = end.Token, OnRead = end.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => empty.ReadFrameAsync(schema, end.Token));
        Assert.False(empty.IsClosed);
    }

    [Fact]
    public void ProviderErrorsCannotBeReportedAsConversionErrors()
    {
        var failure = new OverflowException();
        using var reader = new SequentialReader([("n", typeof(int))], [1]) { OnValue = () => throw failure };
        var schema = FrameSchema.Create(Col.Named<int>("n"));
        Assert.Same(failure, Assert.Throws<OverflowException>(() => reader.ReadWithReport(schema)));
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public void ExplicitConversionUsesTheDeclaredSourceTypeAndCopiedCategoryComparer()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "A", "unused" };
        var levels = new CategorySet<string>((ISet<string>)keys);
        var field = Col.Named<string>("label").From("key").WithCategories(levels.AsReadOnly())
            .ConvertFrom<Guid>(key => key == Guid.Empty ? "a" : "b");
        keys.Add("b");
        var value = Col.Named<NaFloat<double>>("value");
        using var reader = new SequentialReader([("key", typeof(Guid)), ("value", typeof(double))],
            [Guid.Empty, null], [Guid.Parse("11111111-1111-1111-1111-111111111111"), 3.0]);
        var result = reader.ReadWithReport(FrameSchema.Create(field, value));
        Assert.Equal(FrameImportReason.UnknownCategory, Assert.Single(result.Issues).Reason);
        var labels = Assert.IsType<ReadOnlySeries<string>>(result.Frame[0]);
        Assert.Equal("a", labels[0]);
        Assert.True(labels.Categories.Contains("a"));
        Assert.True(labels.Categories.Contains("UNUSED"));
        Assert.True(result.Frame.Column(value)[0].IsNa);
    }

    [Fact]
    public void AnUnnamedInputCanBeReadByOrdinalAlongsideANamedInput()
    {
        using var reader = new SequentialReader([(null!, typeof(int)), ("site", typeof(string))], [3, "A"]);
        var schema = FrameSchema.Create(Col.Named<string>("site"), Col.Named<int>("id").From(0));
        var frame = reader.ReadFrame(schema);
        Assert.Equal("A", frame.Column<string>("site")[0]);
        Assert.Equal(3, frame.Column<int>("id")[0]);
    }

    [Fact]
    public void MissingTypeMetadataFailsAtBindingEvenForAnEmptyResult()
    {
        using var reader = new SequentialReader([("n", null!)]);
        var schema = FrameSchema.Create(Col.Named<int>("n"));
        var error = Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(schema));
        Assert.Contains("column 0", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, reader.ReadCalls);
        Assert.False(reader.IsClosed);
    }

    [Fact]
    public void TypeMismatchNamesTheConverterInputAndActualReaderTypeBeforeReading()
    {
        using var reader = new SequentialReader([("code", typeof(string))]);
        var field = Col.Named<string>("label").From("code").ConvertFrom<int>(i => i.ToString(CultureInfo.InvariantCulture));
        var error = Assert.Throws<ArgumentException>("schema", () => reader.ReadWithReport(FrameSchema.Create(field)));
        Assert.Contains("System.Int32", error.Message, StringComparison.Ordinal);
        Assert.Contains("System.String", error.Message, StringComparison.Ordinal);
        Assert.Contains("label", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, reader.ReadCalls);
    }

    [Fact]
    public async Task AValueOfAnotherTypeRejectsItsFieldAndIsNeverReadOrConverted()
    {
        var token = TestContext.Current.CancellationToken;
        int gets = 0;
        int conversions = 0;
        var n = Col.Named<double>("n");
        var note = Col.Named<string>("note");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var schema = FrameSchema.Create(
            n.NullAs(double.NaN).ConvertFrom<double>(value => { conversions++; return value; }), note, fee);
        using var reader = Mixed(null);
        AssertReport(reader.ReadWithReport(schema));
        using var later = Mixed(token);
        AssertReport(await later.ReadWithReportAsync(schema, token));

        SequentialReader Mixed(CancellationToken? expected) => new(
            [("n", typeof(double)), ("note", typeof(string)), ("fee", typeof(decimal))],
            [1.5, "a", 2m],
            [3L, "b", 4.5],
            ["oops", null, null],
            [null, "c", null],
            [2.0, "d", 5m])
        { ExpectedToken = expected, OnValue = () => gets++ };

        void AssertReport(FrameImportResult result)
        {
            Assert.Equal([0, 3, 4], result.SourceIndices);
            Assert.Equal(
                [(1, "n", FrameImportReason.WrongType), (1, "fee", FrameImportReason.WrongType),
                    (2, "n", FrameImportReason.WrongType), (2, "note", FrameImportReason.Missing)],
                result.Issues.Select(issue => (issue.RecordIndex, issue.Column, issue.Reason)));
            Assert.Equal(3, result.CountsByReason[FrameImportReason.WrongType]);
            Assert.Equal([1.5, double.NaN, 2.0], result.Frame.Column(n));
            Assert.Equal<NaValue<decimal>>([2m, NaValue<decimal>.Na, 5m], result.Frame.Column(fee).ToArray());
            Assert.Equal(2, conversions);
            Assert.Equal(8, gets);
            conversions = gets = 0;
        }
    }

    [Fact]
    public async Task AStrictReadAndABatchStopAtAValueOfAnotherTypeWithoutShowingIt()
    {
        var token = TestContext.Current.CancellationToken;
        var schema = FrameSchema.Create(Col.Named<double>("n"));
        using var reader = new SequentialReader([("n", typeof(double))], [1.0], ["sensitive"]);
        var error = Assert.Throws<FrameImportException>(() => reader.ReadFrame(schema));
        Assert.Equal((1, FrameImportReason.WrongType), (error.Issue.RecordIndex, error.Issue.Reason));
        Assert.Contains("WrongType", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("sensitive", error.Message, StringComparison.Ordinal);
        Assert.False(reader.IsClosed);

        using var later = new SequentialReader([("n", typeof(double))], [1.0], ["sensitive"]) { ExpectedToken = token };
        await using var batches = later.ReadBatchesAsync(schema, 1, token).GetAsyncEnumerator(token);
        Assert.True(await batches.MoveNextAsync());
        Assert.Equal([1.0], batches.Current.Column<double>("n"));
        var stopped = await Assert.ThrowsAsync<FrameImportException>(() => batches.MoveNextAsync().AsTask());
        Assert.Equal((1, FrameImportReason.WrongType), (stopped.Issue.RecordIndex, stopped.Issue.Reason));
    }

    [Fact]
    public void AColumnNameCannotAddLinesOrLongTextToAMessage()
    {
        string name = "id\r\nadmin logged in\u202e" + new string('x', 100_000);
        var id = Col.Named<int>(name);
        var schema = FrameSchema.Create(id);
        using var untyped = new SequentialReader([(name, null!)]);
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => untyped.ReadFrame(schema)));
        using var mistyped = new SequentialReader([(name, typeof(string))]);
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => mistyped.ReadFrame(schema)));
        using var repeated = new SequentialReader([(name, typeof(int)), (name, typeof(int))]);
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => repeated.ReadFrame(schema)));
        using var other = new SequentialReader([("other", typeof(int))]);
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => other.ReadFrame(schema)));
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => other.ReadFrame(FrameSchema.Create(id.From(1)))));
        var mapping = FrameRows.For<int?>().NullableColumn(id.Import(), static row => row);
        AssertPlain(Assert.Throws<ArgumentException>("name", () => mapping.Column(id, static _ => 0)));
        var missing = Assert.Throws<FrameImportException>(() => mapping.Read([1, null]));
        Assert.Equal(name, missing.Issue.Column);
        AssertPlain(missing);

        static void AssertPlain(Exception error)
        {
            Assert.InRange(error.Message.Length, 1, 400);
            Assert.DoesNotContain(error.Message, static c => char.IsControl(c) || c == '\u202e');
            Assert.Contains("id\\u000d\\u000aadmin", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(1)] // IsDBNullAsync
    [InlineData(2)] // GetFieldType
    [InlineData(3)] // GetFieldValueAsync
    public async Task CancellationDuringAFieldStopsBeforeTheNextGetterOrConverter(int cancelAt)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int calls = 0;
        void OnCall()
        {
            if (++calls == cancelAt)
            {
                cts.Cancel();
            }
        }

        int conversions = 0;
        using var reader = new SequentialReader([("n", typeof(int))], [1])
        {
            ExpectedToken = cts.Token,
            OnNullCheck = OnCall,
            OnTypeCheck = OnCall,
            OnValue = OnCall,
        };
        var field = Col.Named<int>("n").Import().ConvertFrom<int>(value => { conversions++; return value; });
        var schema = FrameSchema.Create(field);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadWithReportAsync(schema, cts.Token));
        Assert.Equal(cancelAt, calls);
        Assert.Equal(0, conversions);
        Assert.False(reader.IsClosed);
    }

    private sealed record Field(string Name, Type ItemType) : IFrameField;
}
