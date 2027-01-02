// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Spss.Tests;

// Fixtures/fixtures.py records what pyreadstat reads from each file.
public class ReferenceFileTests
{
    private static readonly JsonElement Files = Load();

    public static TheoryData<string> Names => [.. Files.EnumerateObject().Select(file => file.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public void ReadsWhatPyreadstatReads(string name)
    {
        var expected = Files.GetProperty(name);
        var data = Sav.Read(Sav.Fixture(name));
        Assert.Equal(expected.GetProperty("label").GetString(), data.Label);
        Assert.Equal(expected.GetProperty("rows").GetInt32(), data.Frame.RowCount);
        var columns = expected.GetProperty("columns").EnumerateArray().ToArray();
        Assert.Equal(columns.Length, data.Variables.Count);
        Assert.Equal(columns.Length + data.Variables.Count(variable => variable.ReasonColumn is not null), data.Frame.ColumnCount);
        for (int i = 0; i < columns.Length; i++)
        {
            var variable = data.Variables[i];
            Assert.Equal(columns[i].GetProperty("name").GetString(), variable.Name);
            Assert.Equal(columns[i].GetProperty("label").GetString(), variable.Label);
            Assert.Equal(columns[i].GetProperty("level").GetString(), variable.Level.ToString(), ignoreCase: true);
            Assert.Equal(columns[i].GetProperty("format").GetString(), variable.Format);
            Assert.Equal(variable.Format.StartsWith("TIME", StringComparison.Ordinal), variable.IsTime);
            Assert.Equal(columns[i].GetProperty("values").EnumerateArray().Select(Value), Sav.Values(data, variable.Name));
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ReadsTheCodesThatPyreadstatReads(string name)
    {
        var columns = Files.GetProperty(name).GetProperty("columns").EnumerateArray().ToArray();
        var data = Sav.Read(Sav.Fixture(name));
        var omitted = Sav.Read(Sav.Fixture(name), new() { MissingCodeHandling = SpssMissingCodeHandling.OmitReasons });
        var kept = Sav.Read(Sav.Fixture(name), new() { MissingCodeHandling = SpssMissingCodeHandling.Keep });
        Assert.Equal(columns.Length, omitted.Frame.ColumnCount);
        Assert.Equal(columns.Length, kept.Frame.ColumnCount);
        for (int i = 0; i < columns.Length; i++)
        {
            var variable = data.Variables[i];
            object?[] values = Sav.Values(data, variable.Name);
            object?[] codes = [.. columns[i].GetProperty("kept").EnumerateArray().Select(Value)];
            Assert.Equal(codes, Sav.Values(kept.Frame[i]));
            Assert.Equal(values, Sav.Values(omitted.Frame[i]));

            // Labels, and the codes and the range that mean a missing answer.
            var labels = columns[i].GetProperty("labels").EnumerateArray().ToDictionary(pair => Value(pair[0])!, pair => pair[1].GetString()!);
            Assert.Equal(labels, variable.Codes.Where(code => code.Label is not null).ToDictionary(Code, code => code.Label!));
            Assert.Equal(labels.Values.Distinct().Count() < labels.Count, variable.HasDuplicateLabels);
            Assert.Equal(variable.HasDuplicateLabels ? 0 : labels.Count, LabelCount(data.Frame[variable.Name]!));
            var missing = columns[i].GetProperty("missing").EnumerateArray().Select(range => (Low: End(range[0]), High: End(range[1]))).ToArray();
            Assert.Equal(missing.Where(range => !range.Low.Equals(range.High)).Select(range => new SpssMissingRange((double)range.Low, (double)range.High)),
                variable.MissingRange is { } declared ? [declared] : []);
            Assert.Equal(missing.Where(range => range.Low.Equals(range.High)).Select(range => range.Low).ToHashSet(),
                variable.Codes.Where(code => code.IsMissing && !IsIn(code, variable.MissingRange)).Select(Code).ToHashSet());

            // The reason is the label, or the code if it has none.
            Assert.Equal(missing.Length > 0 ? variable.Name + "_reason" : null, variable.ReasonColumn);
            if (variable.ReasonColumn is { } reasons)
            {
                Assert.Equal(values.Zip(codes, (value, code) => value is null && code is not null
                    ? labels.GetValueOrDefault(code) ?? Convert.ToString(code, CultureInfo.InvariantCulture)
                    : null), Sav.Values(data, reasons));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ReadsTheSameFileInTheOtherByteOrder(string name)
    {
        var bytes = Sav.Fixture(name);
        var swapped = ByteOrder.Swap(bytes);
        Assert.NotEqual(bytes, swapped);
        AssertSame(Sav.Read(bytes), Sav.Read(swapped));
    }

    [Fact]
    public async Task ReadsAStreamThatGivesOneByteAtATimeAndCannotSeek()
    {
        var bytes = Sav.Fixture("texts.sav");
        using var stream = new SlowStream(bytes);
        var data = await SpssFrames.ReadAsync(stream, TestContext.Current.CancellationToken);
        AssertSame(Sav.Read(bytes), data);
    }

    [Fact]
    public void ReadsFromTheCurrentPosition()
    {
        var bytes = Sav.Fixture("survey.sav");
        using var stream = new MemoryStream([1, 2, 3, .. bytes]);
        stream.Position = 3;
        AssertSame(Sav.Read(bytes), SpssFrames.Read(stream));
        Assert.Equal(stream.Length, stream.Position);
        Assert.True(stream.CanRead);
    }

    // SPSS has a value here that is before year 1, which no .NET date can hold.
    [Fact]
    public void NamesTheCellOfADateThatIsOutOfRange()
    {
        var error = Assert.Throws<FrameImportException>(() => Sav.Read(Sav.Fixture("haven/datetime.sav"),
            new() { Limits = new() { Source = "visits" } }));
        Assert.Equal("date.posix", error.Issue.Column);
        Assert.Equal(0, error.Issue.RecordIndex);
        Assert.Equal("visits", error.Issue.Source);
        Assert.Equal(typeof(DateTime), error.Issue.ExpectedType);
        Assert.Equal(FrameImportReason.OutOfRange, error.Issue.Reason);
    }

    private static void AssertSame(SpssDataset expected, SpssDataset actual)
    {
        Assert.Equal(expected.Variables.Select(variable => variable.Name), actual.Variables.Select(variable => variable.Name));
        Assert.Equal(expected.Frame.ColumnCount, actual.Frame.ColumnCount);
        for (int i = 0; i < expected.Frame.ColumnCount; i++)
        {
            Assert.Equal(Sav.Values(expected.Frame[i]), Sav.Values(actual.Frame[i]));
        }

        Assert.Equal(expected.Variables.SelectMany(variable => variable.Codes), actual.Variables.SelectMany(variable => variable.Codes));
        Assert.Equal(expected.Variables.Select(variable => variable.MissingRange), actual.Variables.Select(variable => variable.MissingRange));
    }

    private static object Code(SpssCode code) =>
        code.Value.DataType == SeriesDataType.Float64 ? code.Value.ToFloat64() : code.Value.ToString();

    private static bool IsIn(SpssCode code, SpssMissingRange? range) => range is { } declared
        && code.Value.DataType == SeriesDataType.Float64 && code.Value.ToFloat64() >= declared.Low && code.Value.ToFloat64() <= declared.High;

    // JSON has no infinity, so the file has it as text. No code in the files has the text "inf".
    private static object End(JsonElement end) => Value(end) switch
    {
        "inf" => double.PositiveInfinity,
        "-inf" => double.NegativeInfinity,
        var value => value!,
    };

    private static int LabelCount(ReadOnlySeries column) => column switch
    {
        ReadOnlySeries<string> texts => texts.ValueLabels?.Count ?? 0,
        ReadOnlySeries<NaValue<string>> texts => texts.ValueLabels?.Count ?? 0,
        ReadOnlySeries<double> numbers => numbers.ValueLabels?.Count ?? 0,
        _ => 0,
    };

    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.Number => value.GetDouble(),
        _ => value.GetString(),
    };

    private static JsonElement Load()
    {
        using var document = JsonDocument.Parse(Sav.Fixture("expected.json"));
        return document.RootElement.GetProperty("files").Clone();
    }

    private sealed class SlowStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..1], cancellationToken);
    }
}
