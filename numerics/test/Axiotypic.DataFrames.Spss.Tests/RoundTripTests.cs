// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss.Tests;

// Reads files, writes them and reads the result.
public class RoundTripTests
{
    public static TheoryData<string, SpssMissingCodeHandling> Files =>
        [.. Sav.Fixtures().Where(name => name != "haven/datetime.sav").SelectMany(_ => Enum.GetValues<SpssMissingCodeHandling>(), (name, codes) => (name, codes))];

    // pyreadstat read the committed file, and ReferenceFileTests compares its values with ours.
    [Fact]
    public void WritesTheFileThatPyreadstatRead()
    {
        byte[] expected = Sav.Fixture("written.sav");
        byte[] actual = Sav.Write(WrittenFile.Create());
        expected[WrittenFile.TimeOfWriting].CopyTo(actual, WrittenFile.TimeOfWriting.Start.Value);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReadsTheValuesThatWereWritten()
    {
        var expected = WrittenFile.Create();
        var actual = Sav.Read(Sav.Fixture("written.sav"));
        foreach (string name in new[] { "satisfaction", "duration", "größe", "band", "nine", "story", "visit", "weight" })
        {
            Assert.Equal(expected.Frame[name]!.Length, actual.Frame.RowCount);
            Assert.Equal(Values(expected.Frame[name]!), Sav.Values(actual, name));
        }

        // The reader gives reasons a name of its own, and an empty text where a text was missing without a reason.
        Assert.Equal(["950", null, "Not recorded", "-1", null, null], Sav.Values(actual, "waiting_time_first_reason"));
        Assert.Equal(["yes", null, " no", null, "", "yes"], Sav.Values(actual, "short"));
        Assert.Equal([null, "Refused", null, "dk", null, null], Sav.Values(actual, "short_reason"));
        Assert.Equal(expected.Label, actual.Label);
        Assert.Equal("weight", actual.WeightColumn);
        Assert.Equal(new SpssMissingRange(900, double.PositiveInfinity), actual.Variable("waiting_time_first").MissingRange);
        Assert.Equal("Very long", actual.Frame.Column(Col.Named<double>("waiting_time_second")).ValueLabels[151]);
        Assert.Equal(SpssMeasurementLevel.Ordinal, actual.Variable("band").Level);
        Assert.True(double.IsNegative(actual.Frame.Column(Col.Named<double>("satisfaction"))[4]));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void KeepsWhatItRead(string name, SpssMissingCodeHandling codes)
    {
        var options = new SpssOptions { MissingCodeHandling = codes };
        var expected = Sav.Read(Sav.Fixture(name), options);
        if (name is "codes.sav" or "written.sav" && codes == SpssMissingCodeHandling.OmitReasons)
        {
            // Without its reason, a missing text would be the same as an empty one.
            Assert.Contains("missing text in row", Assert.Throws<ArgumentException>(() => Sav.Write(expected)).Message, StringComparison.Ordinal);
            return;
        }

        if (name == "codes.sav" && codes == SpssMissingCodeHandling.AddReasons)
        {
            // 97 and 98 both mean "No answer" in this column. Write the others.
            var error = Assert.Throws<ArgumentException>(() => Sav.Write(expected));
            Assert.Contains("Row 2, column 'same' has the reason 'No answer', which fits more than one missing code.", error.Message, StringComparison.Ordinal);
            expected = expected.WithFrame([.. expected.Frame.Where(column => column.Name is not ("same" or "same_reason"))]);
        }

        var actual = Sav.Read(Sav.Write(expected), options);
        Assert.Equal(expected.Label, actual.Label);
        Assert.Equal(expected.WeightColumn, actual.WeightColumn);
        Assert.Equal(expected.Frame.Select(column => (column.Name, column.ItemType)), actual.Frame.Select(column => (column.Name, column.ItemType)));
        for (int i = 0; i < expected.Frame.ColumnCount; i++)
        {
            Assert.Equal(Sav.Values(expected.Frame[i]), Sav.Values(actual.Frame[i]));
            Assert.Equal(expected.Frame[i].HasValueLabels, actual.Frame[i].HasValueLabels);
        }

        Assert.Equal(expected.Variables.Count, actual.Variables.Count);
        foreach (var (before, after) in expected.Variables.Zip(actual.Variables))
        {
            Assert.Equal((before.Name, before.Label, before.Level, before.IsTime), (after.Name, after.Label, after.Level, after.IsTime));
            Assert.Equal((before.ReasonColumn, before.MissingRange, before.HasDuplicateLabels), (after.ReasonColumn, after.MissingRange, after.HasDuplicateLabels));
            Assert.Equal(before.Codes.OrderBy(code => $"{code.Value}", StringComparer.Ordinal), after.Codes.OrderBy(code => $"{code.Value}", StringComparer.Ordinal));
            Assert.Equal(before.Format, after.Format);
        }

        // Nothing changes after the first time.
        Assert.Equal(WithoutTime(Sav.Write(expected)), WithoutTime(Sav.Write(actual)));
    }

    [Fact]
    public void KeepsReasonsWithTheirRowsWhenTheFrameChanges()
    {
        var data = Sav.Read(Sav.Fixture("survey.sav"));
        var satisfaction = Col.Named<double>("satisfaction");
        var reason = Col.Named<NaValue<string>>("satisfaction_reason");
        var frame = data.Frame.FilterRows(satisfaction.IsPresent().Not());
        var actual = Sav.Read(Sav.Write(data.WithFrame(frame)));
        Assert.Equal(frame.RowCount, actual.Frame.RowCount);
        Assert.Equal(["Don't know", "Refused", null], actual.Frame.Column(reason).Select(value => value.IsNa ? null : value.Value));
        Assert.Equal("How satisfied were you with your visit?", actual.Variable(satisfaction).Label);

        // Without the column of reasons, the answers are missing for no reason. The codes stay in the description.
        var without = data.WithFrame([.. frame.Where(column => column.Name != reason.Name)]);
        Assert.Null(without.Variable(satisfaction).ReasonColumn);
        actual = Sav.Read(Sav.Write(without));
        Assert.All(actual.Frame.Column(reason), value => Assert.True(value.IsNa));
        Assert.Equal(2, actual.Variable(satisfaction).Codes.Count(code => code.IsMissing));
    }

    [Fact]
    public void KeepsADateColumnWithACodeThatIsNotADate()
    {
        // 99 is a number of seconds, and 100,000 more than a day.
        var data = new SpssDataset(
            [
                ReadOnlySeries.Create(new NaValue<DateOnly>[] { new DateOnly(2024, 2, 29), NaValue<DateOnly>.Na, NaValue<DateOnly>.Na, NaValue<DateOnly>.Na }, "visit"),
                ReadOnlySeries.Create(new NaValue<string>[] { NaValue<string>.Na, "Refused", "2000-01-01", "2000-01-02" }, "why"),
                ReadOnlySeries.Create([99, 100000.25, -5, double.NaN], "duration"),
            ],
            [
                new("visit")
                {
                    Codes = [new(99, "Refused", isMissing: true)],
                    MissingRange = new(SavSeconds(new(2000, 1, 1)), SavSeconds(new(2000, 1, 2))),
                    ReasonColumn = "why",
                },
                new("duration") { Format = "dtime12.2" },
            ]);
        var actual = Sav.Read(Sav.Write(data));
        Assert.Equal(["2024-02-29", null, null, null], Sav.Values(actual, "visit"));
        Assert.Equal([null, "Refused", "2000-01-01", "2000-01-02"], Sav.Values(actual, "visit_reason"));
        Assert.Equal([99.0, 100000.25, -5.0, null], Sav.Values(actual, "duration"));
        Assert.Equal("DTIME12.2", actual.Variable("duration").Format);
        Assert.True(actual.Variable("duration").IsTime);
    }

    // Each block of a compressed file has 8 codes, and 3 columns move the start of a row through the block. The rows fill
    // several blocks of the stream.
    [Fact]
    public async Task WritesManyRowsInSmallBlocks()
    {
        const int Rows = 50_000;
        double[] edges = [-101, -100, -99, -0.0, 0, 1, 150, 151, 152, 0.5, double.NaN, double.Epsilon, double.MaxValue, -1e300];
        double[] numbers = [.. Enumerable.Range(0, Rows).Select(row => edges[Mix(row) % edges.Length])];
        string[] parts = ["", "a", "12345678", "        b", "ßßßßß", "0123456789abcdef"];
        string[] texts = [.. Enumerable.Range(0, Rows).Select(row => parts[Mix(row + Rows) % parts.Length])];
        var data = new SpssDataset([ReadOnlySeries.Create(numbers, "a"), ReadOnlySeries.Create(texts, "b"), ReadOnlySeries.Create([.. numbers[1..], 7], "c")]);
        using var stream = new BlockStream();
        await SpssFrames.WriteAsync(stream, data, TestContext.Current.CancellationToken);
        Assert.InRange(stream.LargestBlock, 1 << 16, (1 << 16) + 1000);
        var actual = Sav.Read(stream.ToArray());
        Assert.Equal(numbers.Select(BitConverter.DoubleToInt64Bits), actual.Frame.Column(Col.Named<double>("a")).Select(BitConverter.DoubleToInt64Bits));
        Assert.Equal(texts, actual.Frame.Column(Col.Named<string>("b")));
        Assert.Equal(numbers[1..].Append(7), actual.Frame.Column(Col.Named<double>("c")));
        Assert.Equal(WithoutTime(stream.ToArray()), WithoutTime(Sav.Write(data)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(504)]
    [InlineData(505)]
    [InlineData(1020)]
    [InlineData(1021)]
    [InlineData(32767)]
    public void KeepsATextOfAnyLength(int length)
    {
        string text = string.Concat(Enumerable.Range(0, length).Select(i => (char)('a' + (i % 23))));
        var data = new SpssDataset([ReadOnlySeries.Create([text, "", text[..^1]], "text"), ReadOnlySeries.Create([1.0, 2, 3], "after")]);

        var actual = Sav.Read(Sav.Write(data));
        Assert.Equal($"A{length}", actual.Variable("text").Format);
        Assert.Equal(Values(data.Frame["text"]!), Sav.Values(actual, "text"));
        Assert.Equal(Values(data.Frame["after"]!), Sav.Values(actual, "after"));
    }

    [Fact]
    public void WritesAFrameWithoutRows()
    {
        var actual = Sav.Read(Sav.Write(new([ReadOnlySeries.Create<double>([], "a"), ReadOnlySeries.Create<string>([], "b")])));
        Assert.Equal(0, actual.Frame.RowCount);
        Assert.Equal(["F8.2", "A1"], actual.Variables.Select(variable => variable.Format));
    }

    // Spreads the rows over the values in an order without a short cycle.
    private static int Mix(int row) => (int)((unchecked((uint)row * 2654435761) >> 8) & 0xFFFF);

    private static double SavSeconds(DateOnly date) => (date.DayNumber - new DateOnly(1582, 10, 14).DayNumber) * 86400.0;

    private static object?[] Values(ReadOnlySeries column) => Sav.Values(column);

    private static byte[] WithoutTime(byte[] file)
    {
        file.AsSpan(WrittenFile.TimeOfWriting).Clear();
        return file;
    }

    private sealed class BlockStream : MemoryStream
    {
        internal int LargestBlock { get; private set; }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            LargestBlock = Math.Max(LargestBlock, buffer.Length);
            return base.WriteAsync(buffer, cancellationToken);
        }
    }
}
