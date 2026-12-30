// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames.Import;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Csv;

public sealed class SchemaTests
{
    [Fact]
    public void MissingTokensMatchByExactNameAndDestinationType()
    {
        var first = Col.Named<double>("x");
        var second = Col.Named<double>("X");
        var schema = FrameSchema.Create(first.NullAs(double.NaN), second.NullAs(double.NaN));
        var options = CsvOptions.Invariant.WithMissingTokens(second, "2").WithMissingTokens(first, "1");
        using var input = Text("x,X\n1,1\n2,2");
        var frame = CsvFrames.ReadFrame(input, schema, options);
        Assert.Equal([double.NaN, 2], frame.Column(first).ToArray());
        Assert.Equal([1, double.NaN], frame.Column(second).ToArray());

        foreach (var invalid in new ColumnRef[] { Col.Named<double>("y"), Col.Named<int>("X") })
        {
            using var unread = Text("x,X\n1,2");
            Assert.Throws<ArgumentException>("schema", () =>
                CsvFrames.ReadFrame(unread, schema, options.WithMissingTokens(invalid, "NA")));
            Assert.Equal(0, unread.Position);
        }
    }

    [Fact]
    public void EverySeriesTypeHasATypedRoundTrip()
    {
        var seen = new HashSet<SeriesDataType>();
        void Check<T>(T value) where T : IEquatable<T>
        {
            var field = Col.Named<T>("x");
            var schema = FrameSchema.Create(field);
            var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(new[] { value }, "x"));
            using var stream = new MemoryStream();
            CsvFrames.Write(stream, frame, schema);
            stream.Position = 0;
            var copy = CsvFrames.ReadFrame(stream, schema);
            Assert.Equal(value, copy.Column(field)[0]);
            Assert.True(seen.Add(Series.GetDataType<T>()));
        }

        Check<double>((double)1);
        Check<float>((float)1);
        Check<Half>((Half)1);
        Check<long>((long)1);
        Check<ulong>((ulong)1);
        Check<int>((int)1);
        Check<uint>((uint)1);
        Check<short>((short)1);
        Check<ushort>((ushort)1);
        Check<sbyte>((sbyte)1);
        Check<byte>((byte)1);
        Check<DateTime64>(new DateTime64(1));
        Check<DateTime>(DateTime.UnixEpoch);
        Check<DateTimeOffset>(DateTimeOffset.UnixEpoch);
        Check<bool>(true);
        Check<char>('Z');
        Check<string>("site");
        Check<NaFloat<double>>((double)1);
        Check<NaFloat<float>>((float)1);
        Check<NaFloat<Half>>((Half)1);
        Check<NaInt<long>>((long)1);
        Check<NaInt<ulong>>((ulong)1);
        Check<NaInt<int>>((int)1);
        Check<NaInt<uint>>((uint)1);
        Check<NaInt<short>>((short)1);
        Check<NaInt<ushort>>((ushort)1);
        Check<NaInt<sbyte>>((sbyte)1);
        Check<NaInt<byte>>((byte)1);
        Check<NaInt<DateTime64>>(new DateTime64(1));
        Check<NaValue<DateTime>>(DateTime.UnixEpoch);
        Check<NaValue<DateTimeOffset>>(DateTimeOffset.UnixEpoch);
        Check<NaValue<bool>>(true);
        Check<NaValue<char>>('Z');
        Check<NaValue<string>>("site");
        Check<Int128>(Int128.MaxValue - 1);
        Check<UInt128>(UInt128.MaxValue - 1);
        Check<NaInt<Int128>>(Int128.MaxValue - 1);
        Check<NaInt<UInt128>>(UInt128.MaxValue - 1);
        Check<decimal>(12.50m);
        Check<NaValue<decimal>>(12.50m);
        Check<DateOnly>(new DateOnly(2024, 2, 29));
        Check<NaValue<DateOnly>>(DateOnly.MinValue);
        Assert.Equal(Enum.GetValues<SeriesDataType>().Length, seen.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DatesMatchTheSharedCsvAndJsonFiles(bool generated)
    {
        var visit = Col.Named<DateOnly>("visit");
        var followUp = Col.Named<NaValue<DateOnly>>("follow_up");
        var schema = FrameSchema.Create(visit, followUp);
        var options = new CsvOptions { Culture = CultureInfo.GetCultureInfo("fr-FR") }.WithMissingTokens(followUp, "NA");
        var settings = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var json = File.ReadAllText(Path.Combine(directory, "dates.json")).TrimEnd();
        var csv = File.ReadAllText(Path.Combine(directory, "dates.csv")).ReplaceLineEndings("\r\n");
        using var input = Text(csv);
        var fromCsv = CsvFrames.ReadFrame(input, schema, options);
        var fromJson = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, settings)!;
        var leapDay = new DateOnly(2024, 2, 29);
        foreach (var frame in new[] { fromCsv, fromJson })
        {
            Assert.Equal([DateOnly.MinValue, leapDay, leapDay, DateOnly.MaxValue], frame.Column(visit).ToArray());
            Assert.Equal<NaValue<DateOnly>>([DateOnly.MinValue, leapDay, default, DateOnly.MaxValue], frame.Column(followUp).ToArray());
        }

        Assert.Equal(json, JsonSerializer.Serialize(fromCsv, settings));
        using var output = new MemoryStream();
        CsvFrames.Write(output, fromJson, schema, options);
        Assert.Equal(csv, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData("2023-02-29")]
    [InlineData("10/01/2024")]
    [InlineData("2024-01-10T00:00:00")]
    [InlineData("2024-01-10Z")]
    [InlineData("2024-01-10+00:00")]
    [InlineData("2024-1-10")]
    [InlineData("2024-01-10\0")]
    [InlineData(" 2024-01-10")]
    [InlineData("\"NA\"")]
    public void OnlyExactDatesAndDeclaredMissingTokensAreAccepted(string text)
    {
        using var input = Text($"visit,follow_up\n{text},{text}");
        var schema = FrameSchema.Create(Col.Named<DateOnly>("visit"), Col.Named<NaValue<DateOnly>>("follow_up"));
        var result = CsvFrames.ReadWithReport(input, schema);
        Assert.Equal(0, result.AcceptedCount);
        Assert.Equal(2, result.Issues.Count);
        Assert.All(result.Issues, issue => Assert.Equal(FrameImportReason.InvalidFormat, issue.Reason));
    }

    [Fact]
    public void ConvertersReportBothReservedIntegersAndSkipOnlyTheirRow()
    {
        var score = Col.Named<NaInt<int>>("score");
        var count = Col.Named<NaInt<short>>("count");
        var schema = FrameSchema.Create(
            score.Import().ConvertFrom<string>(text => int.Parse(text, CultureInfo.InvariantCulture)),
            count.Import().ConvertFrom<int>(n => checked((short)n)));
        using var input = Text("score,count\n5,1\n2147483647,32767\n8,2");

        var result = CsvFrames.ReadWithReport(input, schema);

        Assert.Equal<NaInt<int>>([5, 8], result.Frame.Column(score));
        Assert.Equal<NaInt<short>>([(short)1, (short)2], result.Frame.Column(count));
        Assert.Equal([0, 2], result.SourceIndices);
        Assert.Equal(1, result.RejectedCount);
        Assert.Equal(["score", "count"], result.Issues.Select(issue => issue.Column));
        Assert.All(result.Issues, issue =>
        {
            Assert.Equal(1, issue.RecordIndex);
            Assert.Equal(3, issue.StartLine);
            Assert.Equal(FrameImportReason.OutOfRange, issue.Reason);
        });
    }

    [Fact]
    public void AliasesAndOrdinalsResolveBeforeDataAndConversionsNeverRunForMissingTokens()
    {
        var id = Col.Named<string>("id");
        var number = Col.Named<int>("count");
        var calls = 0;
        var count = number.From("n").NullAs(-1).ConvertFrom<string>(s =>
        {
            calls++;
            return int.Parse(s, CultureInfo.InvariantCulture);
        });
        var options = CsvOptions.Invariant.WithMissingTokens(number, "", "NA");
        using var input = Text("x,n,x\n5,NA,001\n6,3,002\n");
        Assert.Throws<ArgumentException>(() => CsvFrames.ReadFrame(input, FrameSchema.Create(count, id.From("x")), options));
        Assert.Equal(0, calls);
        input.Position = 0;
        var schema = FrameSchema.Create(id.From(2), count);
        var result = CsvFrames.ReadFrame(input, schema, options);
        Assert.Equal(["001", "002"], result.Column(id).ToArray());
        Assert.Equal([-1, 3], result.Column(number).ToArray());
        Assert.Equal(1, calls);
        using var empty = Text("x,n,x");
        var frame = CsvFrames.ReadFrame(empty, schema, options);
        Assert.Empty(frame.Column(number).ToArray());
        using var bad = Text("x\n1");
        Assert.Throws<ArgumentException>(() => CsvFrames.ReadWithReport(bad, schema, options));
    }

    [Fact]
    public void EmptyLiteralAndDeclaredMissingTextStayDistinctAndCollisionsAreRejected()
    {
        var label = Col.Named<NaValue<string>>("label");
        var schema = FrameSchema.Create(label);
        string[] tokens = ["?", "none"];
        var options = CsvOptions.Invariant.WithMissingTokens(label, tokens);
        tokens[0] = "NA";
        using var input = Text("label\n\nNA\n\"?\"\nnone\n#literal");
        var frame = CsvFrames.ReadFrame(input, schema, options);
        Assert.Equal<NaValue<string>>(["", "NA", default, default, "#literal"], frame.Column(label).ToArray());
        using var written = new MemoryStream();
        CsvFrames.Write(written, frame, schema, options);
        Assert.Equal("label\r\n\"\"\r\nNA\r\n?\r\n?\r\n#literal\r\n", Encoding.UTF8.GetString(written.ToArray()));
        using var rejected = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(rejected, frame, schema));
        var collision = CsvOptions.Invariant.WithMissingTokens(label, "?", "NA");
        Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(rejected, frame, schema, collision));
        Assert.True(rejected.CanWrite);
    }

    [Fact]
    public void FieldLimitsCountDecodedCharactersAndKeepTheNextRecordAligned()
    {
        var schema = FrameSchema.Create(Col.Named<string>("s"));
        var options = new CsvOptions { Limits = new() { MaxFieldLength = 2, MaxIssues = 1, Source = "sample" } };
        using var input = Text("s\r\n\"a\"\"\"\r\n\"" + new string('x', 50000) + "\r\ny\"\r\nabc\r\nok");
        var report = CsvFrames.ReadWithReport(input, schema, options);
        Assert.Equal(["a\"", "ok"], report.Frame.Column<string>("s").ToArray());
        Assert.Equal([0, 3], report.SourceIndices);
        Assert.Equal(2, report.CountsByReason[FrameImportReason.FieldTooLong]);
        Assert.True(report.IssuesTruncated);
        var issue = Assert.Single(report.Issues);
        Assert.Equal("sample", issue.Source);
        Assert.Equal(3, issue.StartLine);
        using var longHeader = Text("header\n");
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadFrame(longHeader, schema, options));
        using var tooWide = Text("s\na,b");
        var narrow = new CsvOptions { Limits = new() { MaxColumns = 1 } };
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(tooWide, schema, narrow));
    }

    [Fact]
    public void ExactByteLimitsIncludeUtf8AndNewlinesInBothDirections()
    {
        var schema = FrameSchema.Create(Col.Named<string>("s"));
        using var input = Text("s\r\nβ\r\n");
        var exact = new CsvOptions { MaxBytes = input.Length, Limits = new() { MaxRows = 1 } };
        var frame = CsvFrames.ReadFrame(input, schema, exact);
        using var output = new MemoryStream();
        CsvFrames.Write(output, frame, schema, exact);
        Assert.Equal(input.ToArray(), output.ToArray());
        var shorter = exact with { MaxBytes = exact.MaxBytes - 1 };
        input.Position = 0;
        Assert.Throws<InvalidDataException>(() => CsvFrames.ReadWithReport(input, schema, shorter));
        Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, frame, schema, shorter));
        Assert.True(input.CanRead);
        Assert.True(output.CanWrite);
    }

    [Fact]
    public void OverflowNaSentinelsAndUnrecognizedCategoriesRejectWholeRows()
    {
        var n = Col.Named<NaInt<byte>>("n");
        var score = Col.Named<float>("score");
        var label = Col.Named<string>("label");
        var levels = new CategorySet<string>(["A", "B"], ordered: true);
        var schema = FrameSchema.Create(n, score, label.WithCategories(levels.AsReadOnly()));
        var options = CsvOptions.Invariant.WithMissingTokens(n, "");
        using var input = Text($"n,score,label\n{NaInt<byte>.Sentinel},1e999,C\n,1,A\n0,NaN,B\n5,0,B");
        var report = CsvFrames.ReadWithReport(input, schema, options);
        Assert.Equal([1, 3], report.SourceIndices);
        Assert.Equal(2, report.CountsByReason[FrameImportReason.OutOfRange]);
        Assert.Equal(1, report.CountsByReason[FrameImportReason.UnknownCategory]);
        Assert.Equal(1, report.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.True(report.Frame.Column(n)[0].IsNa);
        Assert.Equal(5, (byte)report.Frame.Column(n)[1]);
    }

    [Fact]
    public void OffsetAndUtcDatesAreIndependentOfTheLocalTimeZone()
    {
        var when = Col.Named<DateTimeOffset>("when");
        var utc = Col.Named<DateTime>("utc");
        var schema = FrameSchema.Create(when, utc);
        const string clock = "2026-04-17T08:15:00.0000000";
        using var input = Text($"when,utc\n{clock}+05:30,{clock}Z\n{clock},{clock}Z\n{clock}+00:00,{clock}-04:00\n{clock}Z,{clock}");
        var result = CsvFrames.ReadWithReport(input, schema);
        Assert.Equal([0, 3], result.SourceIndices);
        Assert.Equal(["when", "utc"], result.Issues.Select(i => i.Column));
        using var output = new MemoryStream();
        CsvFrames.Write(output, result.Frame, schema);
        output.Position = 0;
        var copy = CsvFrames.ReadFrame(output, schema);
        Assert.Equal(TimeSpan.FromMinutes(330), copy.Column(when)[0].Offset);
        Assert.Equal(DateTimeKind.Utc, copy.Column(utc)[0].Kind);
        Assert.Equal(TimeSpan.Zero, copy.Column(when)[1].Offset);
        Assert.Equal(DateTimeKind.Unspecified, copy.Column(utc)[1].Kind);
        var local = DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Local);
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(new[] { local }, "utc"));
        Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, frame, FrameSchema.Create(utc)));
    }

    [Fact]
    public void InvalidOutputMappingsFailBeforeWritingTheHeader()
    {
        var x = Col.Named<int>("x");
        var y = Col.Named<int>("y");
        using var input = Text("x,y\n1,2");
        var frame = CsvFrames.ReadFrame(input, FrameSchema.Create(x, y));
        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => CsvFrames.Write(output, frame, FrameSchema.Create(x.From(1), y)));
        Assert.Throws<ArgumentException>(() => CsvFrames.Write(output, frame, FrameSchema.Create(x.From("y"), y)));
        var convert = x.Import().ConvertFrom<string>(s => int.Parse(s, CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentException>(() => CsvFrames.Write(output, frame, FrameSchema.Create(convert)));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void ScalarParsersRejectTrailingNullCharactersAndHugeExponents()
    {
        var schema = FrameSchema.Create(Col.Named<int>("i"), Col.Named<decimal>("d"), Col.Named<double>("f"));
        using var input = Text("i,d,f\n1\0,1e-99999999999999999999,1\0\n2,1e99999999999999999999,1e999\n3,0e99999999999999999999,2");
        var result = CsvFrames.ReadWithReport(input, schema);
        Assert.Equal([2], result.SourceIndices);
        Assert.Equal(2, result.CountsByReason[FrameImportReason.InvalidFormat]);
        Assert.Equal(3, result.CountsByReason[FrameImportReason.OutOfRange]);
        Assert.Equal(0m, result.Frame.Column<decimal>("d")[0]);
    }

    [Fact]
    public void ANameFromAHeaderCannotAddLinesOrLongTextToAMessage()
    {
        // A program often builds its schema from the header of a file that it does not trust.
        string hostile = "id\r\nadmin logged in\u202e" + new string('x', 100_000);
        string header = $"\"{hostile}\"";
        using var sample = Text(header + "\n");
        string name = CsvFrames.Preview(sample, 0).Columns[0].Name;
        Assert.Equal(hostile, name);

        var id = Col.Named<int>(name);
        var schema = FrameSchema.Create(id);
        using var invalid = Text(header + "\n1\nbad");
        var rejected = Assert.Throws<FrameImportException>(() => CsvFrames.ReadFrame(invalid, schema));
        Assert.Equal(hostile, rejected.Issue.Column);
        AssertPlain(rejected);

        using var absent = Text("other\n1");
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.ReadFrame(absent, schema)));
        using var repeated = Text($"{header},{header}\n1,2");
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.ReadFrame(repeated, schema)));
        using var narrow = Text("other\n1");
        var second = FrameSchema.Create(id.From(1));
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.ReadFrame(narrow, second)));

        using var output = new MemoryStream();
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1], name));
        var optional = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([NaInt<int>.Na], name));
        var mistyped = CsvOptions.Invariant.WithMissingTokens(Col.Named<double>(name), "1");
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.Write(output, frame, schema, mistyped)));
        var overlong = new CsvOptions { Limits = new() { MaxFieldLength = 0 } }.WithMissingTokens(id, "1");
        AssertPlain(Assert.Throws<ArgumentException>(() => CsvFrames.Write(output, frame, schema, overlong)));
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.Write(output, frame, second)));
        var twice = FrameSchema.Create(id, Col.Named<int>("other").From(name));
        var both = ReadOnlyDataFrame.Create(frame[0], ReadOnlySeries.Create([1], "other"));
        AssertPlain(Assert.Throws<ArgumentException>("schema", () => CsvFrames.Write(output, both, twice)));
        var converted = FrameSchema.Create(id.Import().ConvertFrom<string>(static _ => 0));
        AssertPlain(Assert.Throws<ArgumentException>(() => CsvFrames.Write(output, frame, converted)));
        Assert.Equal(0, output.Length);

        var collision = CsvOptions.Invariant.WithMissingTokens(id, "1");
        AssertPlain(Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, frame, schema, collision)));
        var untold = FrameSchema.Create(Col.Named<NaInt<int>>(name));
        AssertPlain(Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, optional, untold)));
        var level = FrameSchema.Create(id.WithCategories(new CategorySet<int>([2]).AsReadOnly()));
        AssertPlain(Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, frame, level)));
        var small = new CsvOptions { Limits = new() { MaxFieldLength = 2 } };
        AssertPlain(Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, frame, schema, small)));

        static void AssertPlain(Exception error)
        {
            Assert.InRange(error.Message.Length, 1, 400);
            Assert.DoesNotContain(error.Message, static c => char.IsControl(c) || c == '\u202e');
            Assert.Contains("id\\u000d\\u000aadmin", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ATextThatCannotBeWrittenNamesItsRecordAndColumn()
    {
        var note = Col.Named<string>("note");
        var schema = FrameSchema.Create(Col.Named<int>("id"), note);
        using var output = new MemoryStream();
        var limits = new CsvOptions { Limits = new() { MaxFieldLength = 4 } };
        var overlong = Assert.Throws<InvalidOperationException>(
            () => CsvFrames.Write(output, Frame("a", "abcde"), schema, limits));
        Assert.StartsWith("Record 1, column 'note'", overlong.Message, StringComparison.Ordinal);
        var header = FrameSchema.Create(note.From("remark"));
        var tooWide = Assert.Throws<InvalidOperationException>(
            () => CsvFrames.Write(output, Frame("a", "b"), header, limits));
        Assert.StartsWith("The header of column 'note'", tooWide.Message, StringComparison.Ordinal);

        // UTF-8 has no form for half of a surrogate pair.
        foreach (string text in new[] { "\ud83c", "a,\udf3f", "\"\ud83c\"", "\udf3f\ud83c" })
        {
            var error = Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, Frame("🌿", text), schema));
            Assert.StartsWith("Record 1, column 'note'", error.Message, StringComparison.Ordinal);
            Assert.Contains("surrogate", error.Message, StringComparison.Ordinal);
        }

        var letter = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(['\ud83c'], "letter"));
        var single = FrameSchema.Create(Col.Named<char>("letter"));
        Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, letter, single));
        var alias = FrameSchema.Create(note.From("\ud83c"));
        var badHeader = Assert.Throws<InvalidOperationException>(() => CsvFrames.Write(output, Frame("a", "b"), alias));
        Assert.StartsWith("The header of column 'note'", badHeader.Message, StringComparison.Ordinal);

        static ReadOnlyDataFrame Frame(string first, string second) => ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([1, 2], "id"), ReadOnlySeries.Create([first, second], "note"));
    }

    [Fact]
    public void OnlyBooleanAndDateTime64FieldsIgnoreWhiteSpaceAroundTheValue()
    {
        Assert.True(Accepts<bool>("true"));
        Assert.True(Accepts<DateTime64>("2026-04-17"));
        Assert.False(Accepts<int>("1"));
        Assert.False(Accepts<double>("1.5"));
        Assert.False(Accepts<decimal>("1.5"));
        Assert.False(Accepts<char>("a"));
        Assert.False(Accepts<DateTime>("2026-04-17T08:15:00.0000000Z"));
        Assert.False(Accepts<DateTimeOffset>("2026-04-17T08:15:00.0000000Z"));

        static bool Accepts<T>(string value) where T : IEquatable<T>
        {
            using var input = Text($"x\n{value}\n {value} \n");
            var result = CsvFrames.ReadWithReport(input, FrameSchema.Create(Col.Named<T>("x")));
            Assert.Equal(0, result.SourceIndices[0]);
            return result.RejectedCount == 0;
        }
    }

    private static MemoryStream Text(string text) => new(Encoding.UTF8.GetBytes(text));
}
