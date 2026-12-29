// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
        Assert.Equal(columns.Length, data.Frame.ColumnCount);
        for (int i = 0; i < columns.Length; i++)
        {
            var variable = data.Variables[i];
            Assert.Equal(columns[i].GetProperty("name").GetString(), variable.Name);
            Assert.Equal(variable.Name, data.Frame[i].Name);
            Assert.Equal(columns[i].GetProperty("label").GetString(), variable.Label);
            Assert.Equal(columns[i].GetProperty("level").GetString(), variable.Level.ToString(), ignoreCase: true);
            Assert.Equal(columns[i].GetProperty("format").GetString(), variable.Format);
            Assert.Equal(variable.Format.StartsWith("TIME", StringComparison.Ordinal), variable.IsTime);
            Assert.Equal(columns[i].GetProperty("values").EnumerateArray().Select(Value), Sav.Values(data.Frame[i]));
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
        Assert.Equal("visits", error.Issue.Source);
        Assert.Equal(typeof(DateTime), error.Issue.ExpectedType);
        Assert.Equal(FrameImportReason.OutOfRange, error.Issue.Reason);
    }

    private static void AssertSame(SpssDataset expected, SpssDataset actual)
    {
        Assert.Equal(expected.Variables.Select(variable => variable.Name), actual.Variables.Select(variable => variable.Name));
        for (int i = 0; i < expected.Frame.ColumnCount; i++)
        {
            Assert.Equal(Sav.Values(expected.Frame[i]), Sav.Values(actual.Frame[i]));
        }
    }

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
