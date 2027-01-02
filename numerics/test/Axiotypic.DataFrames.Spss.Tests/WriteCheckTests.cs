// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Spss.Tests;

// What the writer refuses, before it writes a byte.
public class WriteCheckTests
{
    private static readonly NaValue<string> s_none = NaValue<string>.Na;

    [Theory]
    [InlineData("1st", "does not start with a letter")]
    [InlineData("#temporary", "does not start with a letter")]
    [InlineData("$sysmis", "does not start with a letter")]
    [InlineData("two words", "has a character other than a letter")]
    [InlineData("a=b", "has a character other than a letter")]
    [InlineData("a\tb", "has a character other than a letter")]
    [InlineData("With", "is a keyword")]
    [InlineData("ééééééééééééééééééééééééééééééééé", "has more than 64 bytes")]
    [InlineData("\ud83d", "does not start with a letter")]
    [InlineData("x\ud83d", "has a character other than a letter")]
    public void RefusesAName(string name, string problem) =>
        Refuses(new([ReadOnlySeries.Create([1.0], "first"), ReadOnlySeries.Create([1.0], name)]), $"' {problem}");

    [Theory]
    [InlineData("éééééééééééééééééééééééééééééééé")] // 64 bytes.
    [InlineData("@home")]
    [InlineData("q1.a_b#$@")]
    [InlineData("हिन्दी")] // Has marks for vowels.
    [InlineData("名前")]
    public void KeepsAName(string name) =>
        Assert.Equal(name, Assert.Single(Sav.Read(Sav.Write(new([ReadOnlySeries.Create([1.0], name)]))).Variables).Name);

    [Fact]
    public void RefusesNamesThatDifferOnlyInCapitalLetters() => Refuses(
        new([ReadOnlySeries.Create([1.0], "age"), ReadOnlySeries.Create([1.0], "Age")]), "Two columns have the name 'Age', apart from capital letters.");

    // An old program shows the short names. The parts of a long text need some too.
    [Fact]
    public void GivesEachVariableAShortNameOfItsOwn()
    {
        string[] names = ["satisfaction_1", "satisfaction_2", "satisfac", "V1", "größe", "v3", "a_very_long_name"];
        var frame = names.Select(name => (ReadOnlySeries)ReadOnlySeries.Create([1.0], name)).Append(ReadOnlySeries.Create([new string('x', 600)], "text"));
        byte[] bytes = Sav.Write(new([.. frame]));
        Assert.Contains("V2=satisfaction_1\tV4=satisfaction_2\tSATISFAC=satisfac\tV1=V1\tV5=größe\tV3=v3\tA_VERY_L=a_very_long_name\tTEXT=text",
            System.Text.Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        Assert.Equal([.. names, "text"], Sav.Read(bytes).Variables.Select(variable => variable.Name));
    }

    [Fact]
    public void RefusesATypeThatSpssDoesNotHave() => Refuses(new([ReadOnlySeries.Create([DateTimeOffset.UnixEpoch], "at")]),
        "Column 'at' has the type DateTimeOffset, which SPSS does not have.");

    [Fact]
    public void WritesEachTypeOfNumber()
    {
        ReadOnlySeries[] columns =
        [
            ReadOnlySeries.Create([(sbyte)-5, (sbyte)7]), ReadOnlySeries.Create([(short)-5, (short)7]), ReadOnlySeries.Create([-5, 7]),
            ReadOnlySeries.Create([-5L, 7L]), ReadOnlySeries.Create([-5f, 7f]), ReadOnlySeries.Create([(Half)(-5), (Half)7]),
            ReadOnlySeries.Create([-5m, 7m]), ReadOnlySeries.Create(new NaInt<sbyte>[] { -5, 7 }), ReadOnlySeries.Create(new NaInt<short>[] { -5, 7 }),
            ReadOnlySeries.Create(new NaInt<int>[] { -5, 7 }), ReadOnlySeries.Create(new NaInt<long>[] { -5, 7 }),
            ReadOnlySeries.Create(new NaFloat<float>[] { -5, 7 }), ReadOnlySeries.Create(new NaFloat<double>[] { -5, 7 }),
            ReadOnlySeries.Create(new NaFloat<Half>[] { (Half)(-5), (Half)7 }), ReadOnlySeries.Create(new NaValue<decimal>[] { -5, 7 }),
        ];
        ReadOnlySeries[] unsigned =
        [
            ReadOnlySeries.Create([(byte)5, (byte)7]), ReadOnlySeries.Create([(ushort)5, (ushort)7]), ReadOnlySeries.Create([5u, 7u]),
            ReadOnlySeries.Create([5ul, 7ul]), ReadOnlySeries.Create(new NaInt<byte>[] { 5, 7 }), ReadOnlySeries.Create(new NaInt<ushort>[] { 5, 7 }),
            ReadOnlySeries.Create(new NaInt<uint>[] { 5, 7 }), ReadOnlySeries.Create(new NaInt<ulong>[] { 5, 7 }),
        ];
        Assert.All(columns, column => Assert.Equal([-5.0, 7.0], WriteAndRead(column)));
        Assert.All(unsigned, column => Assert.Equal([5.0, 7.0], WriteAndRead(column)));
        Assert.Equal([1.0, 0.0], WriteAndRead(ReadOnlySeries.Create([true, false])));
    }

    [Fact]
    public void WritesAMissingValueOfEachType()
    {
        ReadOnlySeries[] columns =
        [
            ReadOnlySeries.Create([NaInt<sbyte>.Na]), ReadOnlySeries.Create([NaInt<ulong>.Na]), ReadOnlySeries.Create([NaFloat<float>.Na]),
            ReadOnlySeries.Create([NaValue<decimal>.Na]), ReadOnlySeries.Create([NaValue<bool>.Na]), ReadOnlySeries.Create([NaValue<DateOnly>.Na]),
            ReadOnlySeries.Create([NaValue<DateTime>.Na]), ReadOnlySeries.Create([Half.NaN]), ReadOnlySeries.Create([float.NaN]),
        ];
        Assert.All(columns, column => Assert.Equal([null], WriteAndRead(column)));
        Assert.Equal([""], WriteAndRead(ReadOnlySeries.Create([s_none])));
    }

    [Fact]
    public void RefusesANumberThatADoubleCannotHold()
    {
        const string Problem = "Row 1, column 'n' has a number with more digits than SPSS can store.";
        Refuses(Column(0L, (1L << 53) + 1), Problem);
        Refuses(Column(0L, long.MaxValue), Problem);
        Refuses(Column(0UL, ulong.MaxValue), Problem);
        Refuses(Column(0m, 0.12345678901234567m), Problem);
        Refuses(Column(0m, decimal.MaxValue), Problem);
        Assert.Equal([(double)(1L << 60), -9007199254740994.0], WriteAndRead(ReadOnlySeries.Create([1L << 60, -((1L << 53) + 2)])));
        Assert.Equal([0.1, 99999999999999.9], WriteAndRead(ReadOnlySeries.Create([0.1000m, 99999999999999.9m])));
    }

    [Fact]
    public void RefusesANumberThatMeansMissing()
    {
        const string Problem = "Row 1, column 'n' is infinite, or the lowest number";
        Refuses(Column(0, double.PositiveInfinity), Problem);
        Refuses(Column(0, double.NegativeInfinity), Problem);
        Refuses(Column(0, -double.MaxValue), Problem);
    }

    [Fact]
    public void RefusesADateBeforeTheCalendarOfSpss()
    {
        const string Problem = "Row 1, column 'n' has a date before 15 October 1582";
        Refuses(Column(new(2024, 1, 1), new DateOnly(1582, 10, 14)), Problem);
        Refuses(Column(new(2024, 1, 1), default(DateTime)), Problem);
    }

    [Fact]
    public void RefusesATimeThatRoundsPastTheLastDate()
    {
        // Around the end of year 9999 the doubles are 2^-15 seconds apart, just over 305 ticks.
        // The last 152 ticks round to midnight in year 10000.
        const string Problem = "Row 1, column 'n' has a time that rounds past 31 December 9999";
        Refuses(Column(DateTime.UnixEpoch, DateTime.MaxValue), Problem);
        Refuses(Column<NaValue<DateTime>>(NaValue<DateTime>.Na, DateTime.MaxValue.AddTicks(-151)), Problem);
        Refuses(Described([DateTime.UnixEpoch], new("n") { Codes = [new(SeriesValue.FromDateTime(DateTime.MaxValue), "Later")] }),
            "A code of 'n' is not a number or a date that SPSS can store.");

        var last = Sav.Read(Sav.Write(Column(DateTime.MaxValue.AddTicks(-152))));
        Assert.Equal(DateTime.MaxValue.AddTicks(-304), last.Frame.Column<NaValue<DateTime>>("n")[0].Value);
    }

    // The precision in seconds depends on the distance from October 1582.
    [Fact]
    public void KeepsATimeToThePrecisionOfADouble()
    {
        DateTime[] times = [new(2024, 2, 29, 23, 59, 59, 999, 999), new DateTime(9999, 12, 31).AddTicks(1234567), new(1582, 10, 15, 0, 0, 0, 1)];
        var actual = Sav.Read(Sav.Write(new([ReadOnlySeries.Create(times, "t")]))).Frame.Column(Col.Named<NaValue<DateTime>>("t"));
        Assert.All(times.Zip(actual), pair => Assert.InRange(Math.Abs((pair.First - pair.Second.Value).Ticks), 0, pair.First.Year > 9000 ? 200 : 10));
    }

    [Fact]
    public void RefusesATextThatWouldChange()
    {
        Refuses(Column("a", "b "), "Row 1, column 'n' ends with a space");
        Refuses(Column("a", "b\0"), "Row 1, column 'n' ends with a space");
        Refuses(Column("a", "\ud83d"), "Row 1, column 'n' has half of a surrogate pair");
        Refuses(Column("a", new string('é', 16384)), "Row 1, column 'n' has 32768 bytes in UTF-8. SPSS allows 32767.");
        Refuses(Column(["a", "", s_none]), "Column 'n' has a missing text in row 2 and an empty one in row 1.");
        Assert.Equal(["a", " b", ""], WriteAndRead(ReadOnlySeries.Create(new NaValue<string>[] { "a", " b", s_none })));
    }

    [Fact]
    public void RefusesALabelThatWouldBeCut()
    {
        Refuses(Described([1.0], new("n") { Label = new('x', 257) }), "The label of 'n' has 257 bytes in UTF-8. SPSS allows 256.");
        Refuses(Described([1.0], new("n") { Codes = [new(1, new string('é', 61))] }), "The label of a code of 'n' has 122 bytes in UTF-8. SPSS allows 120.");
        Refuses(new(ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1.0], "n")), label: new('x', 65)), "The label of the file has 65 bytes");
        Refuses(Described([1.0], new("n") { Label = "x " }), "The label of 'n' ends with a space");
    }

    [Fact]
    public void RefusesTooManyMissingCodes()
    {
        SpssCode[] four = [new(1, isMissing: true), new(2, isMissing: true), new(3, isMissing: true), new(4, isMissing: true)];
        Refuses(Described([1.0], new("n") { Codes = four }), "'n' has 4 missing codes. SPSS allows three, or a range and one more.");
        Refuses(Described([1.0], new("n") { Codes = four, MissingRange = new(3, 9) }), "'n' has 2 missing codes outside its range.");
        Refuses(Described([1.0], new("n") { MissingRange = new(9, 3) }), "does not go from a lower to a higher number");
        Refuses(Described([1.0], new("n") { MissingRange = new(double.NaN, 3) }), "does not go from a lower to a higher number");
        Refuses(Described(["a"], new("n") { MissingRange = new(1, 3) }), "SPSS allows up to three single codes for a text.");
        Refuses(Described(["a"], new("n") { Codes = [new("ninebytes", isMissing: true)] }), "A missing code of 'n' has 9 bytes in UTF-8. SPSS allows 8.");
        var kept = Sav.Read(Sav.Write(Described([1.0, 4, 2], new("n") { Codes = four, MissingRange = new(2, 9) })), new() { MissingCodeHandling = SpssMissingCodeHandling.Keep });
        Assert.Equal(new SpssMissingRange(2, 9), kept.Variable("n").MissingRange);
        Assert.Equal(1.0, Assert.Single(kept.Variable("n").Codes).Value.ToFloat64());
    }

    [Fact]
    public void RefusesAMissingRangeWithoutARepresentableCode()
    {
        const string Problem = "The range of missing codes of 'n'";
        Refuses(Described([1.0], new("n") { MissingRange = new(double.PositiveInfinity, double.PositiveInfinity) }), Problem);
        Refuses(Described([1.0], new("n") { MissingRange = new(double.NegativeInfinity, double.NegativeInfinity) }), Problem);
        Refuses(Described([1.0], new("n") { MissingRange = new(double.NegativeInfinity, -double.MaxValue) }), Problem);
    }

    [Theory]
    [InlineData("1e400")]
    [InlineData("-1e400")]
    [InlineData("-1.7976931348623157E+308")]
    public void RefusesAReasonThatIsNotAStorableNumber(string reason)
    {
        var variable = new SpssVariable("n") { MissingRange = new(double.NegativeInfinity, double.PositiveInfinity), ReasonColumn = "why" };
        Refuses(WithReasons(variable, double.NaN, reason), "Row 0, column 'n' has the reason");
    }

    [Fact]
    public void KeepsTheExtremeCodesOfAnOpenRange()
    {
        var range = new SpssMissingRange(double.NegativeInfinity, double.PositiveInfinity);
        var variable = new SpssVariable("n") { MissingRange = range, ReasonColumn = "why" };
        foreach (double code in new[] { Math.BitIncrement(-double.MaxValue), double.MaxValue })
        {
            var bytes = Sav.Write(WithReasons(variable, double.NaN, code.ToString(CultureInfo.InvariantCulture)));
            var kept = Sav.Read(bytes, new() { MissingCodeHandling = SpssMissingCodeHandling.Keep });
            Assert.Equal(range, kept.Variable("n").MissingRange);
            Assert.Equal(code, kept.Frame.Column<double>("n")[0]);
        }
    }

    [Fact]
    public void RefusesAReasonForTheSystemMissingValue()
    {
        var variable = new SpssVariable("n") { Codes = [new(double.NaN, "Lost", isMissing: true)], ReasonColumn = "why" };
        Refuses(WithReasons(variable, double.NaN, "Lost"), "Row 0, column 'n' has the reason");
    }

    [Fact]
    public void WritesAHalfPrecisionCodeWithItsLabel()
    {
        var code = new SpssCode(SeriesValue.FromFloat16((Half)1.5), "Some");
        var data = Described([(Half)1.5], new("n") { Codes = [code] });
        var saved = Sav.Read(Sav.Write(data));
        Assert.Equal(new SpssCode(1.5, "Some"), Assert.Single(saved.Variable("n").Codes));
    }

    [Fact]
    public void RefusesACodeThatDoesNotFitItsColumn()
    {
        Refuses(Described([1.0], new("n") { Codes = [new("a", "A")] }), "A code of 'n' is not a number or a date that SPSS can store.");
        Refuses(Described([1.0], new("n") { Codes = [new(double.PositiveInfinity, "A")] }), "A code of 'n' is not a number or a date that SPSS can store.");
        Refuses(Described([1.0], new("n") { Codes = [new(-double.MaxValue, "A")] }), "A code of 'n' is not a number or a date that SPSS can store.");
        Refuses(Described(["a"], new("n") { Codes = [new(1, "A")] }), "A code of 'n' is not a text, but the column has texts.");
        Refuses(Described([1.0], new("n") { Codes = [new(1, "A"), new(1.0, "B")] }), "The description of 'n' has the code '1' twice.");
    }

    [Fact]
    public void JoinsTheLabelsOfTheFrameAndTheDescription()
    {
        var column = ReadOnlySeries.Create([1, 2, 3], "n", valueLabels: new ReadOnlyValueLabelCollection<int>([new(1, "One"), new(2, "Two")]));
        var data = new SpssDataset([column], [new("n") { Codes = [new(3, "Three"), new(2, isMissing: true)] }]);
        var codes = Sav.Read(Sav.Write(data)).Variable("n").Codes;
        Assert.Equal([(1.0, "One", false), (2.0, "Two", true), (3.0, "Three", false)],
            codes.Select(code => (code.Value.ToFloat64(), code.Label, code.IsMissing)).Order());
        Refuses(new([column], [new("n") { Codes = [new(1, "First")] }]), "The code '1' of 'n' has one label in the frame, 'One', and another in its description, 'First'.");
    }

    [Fact]
    public void RefusesAReasonThatIsNotACode()
    {
        var variable = new SpssVariable("n")
        {
            Codes = [new(98, "Don't know", isMissing: true), new(99, "97", isMissing: true), new(1, "Refused")],
            MissingRange = new(90, 98),
            ReasonColumn = "why",
        };
        Refuses(WithReasons(variable, 1, "Refused"), "has both a value and a reason");
        Refuses(WithReasons(variable, double.NaN, "Refused"), "has the reason 'Refused', which is not a missing code in its description");
        Refuses(WithReasons(variable, double.NaN, "89"), "has the reason '89', which is not a missing code");
        Refuses(WithReasons(variable, double.NaN, "98"), "has the reason '98', which is not a missing code");
        Refuses(WithReasons(variable, double.NaN, "97"), "has the reason '97', which fits more than one missing code");
        Refuses(WithReasons(variable, 98, s_none), "has the value 98, which is a code for a missing answer");
        Refuses(WithReasons(variable, 90.5, s_none), "has the value 90.5, which is a code for a missing answer");
    }

    [Fact]
    public void RefusesAFormatThatDoesNotFit()
    {
        Refuses(Described([1.0], new("n") { Format = "DATE11" }), "The format DATE11 of 'n' does not fit its type in the frame, Double.");
        Refuses(Described([new DateOnly(2024, 1, 1)], new("n") { Format = "DATETIME20" }), "The format DATETIME20 of 'n' does not fit");
        Refuses(Described(["a"], new("n") { Format = "F8.2" }), "The format F8.2 of 'n' does not fit");
        Refuses(Described([1.0], new("n") { Format = "A8" }), "The format A8 of 'n' does not fit");
    }

    [Theory]
    [InlineData("f8.2", "F8.2")]
    [InlineData("F8", "F8.0")]
    [InlineData("A32767", "A32767")]
    [InlineData("AHEX4", "AHEX4")]
    [InlineData("comma12.2", "COMMA12.2")]
    public void ReadsAFormat(string text, string expected) => Assert.Equal(expected, new SpssVariable("n") { Format = text }.Format);

    // An empty format is that of a description that sets none, so a copy of it must work.
    [Fact]
    public void HasAnEmptyFormatUntilYouSetOne()
    {
        var variable = new SpssVariable("n");
        Assert.Equal("", variable.Format);
        Assert.Equal("", new SpssVariable("n") { Format = variable.Format }.Format);
        Assert.Equal("F8.2", Sav.Read(Sav.Write(Described([1.0], variable))).Variable("n").Format);
    }

    [Theory]
    [InlineData("8.2")]
    [InlineData("F")]
    [InlineData("F0")]
    [InlineData("F41")]
    [InlineData("F2.2")]
    [InlineData("F8.")]
    [InlineData("F8.2.1")]
    [InlineData("F-8")]
    [InlineData("A0")]
    [InlineData("A32768")]
    [InlineData("A8.1")]
    [InlineData("AHEX3")]
    [InlineData("FLOAT8")]
    public void RefusesAFormatThatSpssDoesNotHave(string text) =>
        Assert.Contains("is not a display format", Assert.Throws<ArgumentException>(() => new SpssVariable("n") { Format = text }).Message, StringComparison.Ordinal);

    [Fact]
    public void WidensATextForItsValuesAndCodes()
    {
        var data = Described(["abc"], new("n") { Format = "A2", Codes = [new("abcde", "Unused")] });
        Assert.Equal("A5", Sav.Read(Sav.Write(data)).Variable("n").Format);
        Assert.Equal("AHEX20", Sav.Read(Sav.Write(Described(["abc"], new("n") { Format = "AHEX20" }))).Variable("n").Format);
    }

    [Fact]
    public void RefusesAFrameWithoutColumnsAndWeightsThatAreTexts()
    {
        Refuses(new(ReadOnlyDataFrame.Empty), "The frame has no columns");
        Refuses(new([ReadOnlySeries.Create(["a"], "n")], weightColumn: "n"), "The column of weights, 'n', does not have numbers.");
    }

    [Fact]
    public void ChecksTheDescriptionsOfADataset()
    {
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1.0], "n"), ReadOnlySeries.Create([s_none], "why")];
        Contains("The frame has no column 'other'.", () => new(frame, [new("other")]));
        Contains("The frame has no column 'other' for the weights.", () => new(frame, weightColumn: "other"));
        Contains("Two descriptions have the name 'n'.", () => new(frame, [new("n"), new("n")]));
        Contains("'n' needs a column of reasons of its own", () => new(frame, [new("n") { ReasonColumn = "other" }]));
        Contains("'n' needs a column of reasons of its own", () => new(frame, [new("n") { ReasonColumn = "n" }]));
        Contains("'why' is a column of reasons, so it cannot have a description.", () => new(frame, [new("n") { ReasonColumn = "why" }, new("why")]));
        Contains("Each column of the frame needs a name of its own.", () => new([ReadOnlySeries.Create([1.0])]));
        Contains("Each column of the frame needs a name of its own.", () => new([frame[0], frame[0]]));
        Assert.Equal(["n", "why"], new SpssDataset(frame).Variables.Select(variable => variable.Name));
        Assert.Equal("n", Assert.Single(new SpssDataset(frame, [new("n") { ReasonColumn = "why" }]).Variables).Name);

        static void Contains(string message, Func<SpssDataset> create) =>
            Assert.Contains(message, Assert.Throws<ArgumentException>(create).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CopiesADescription()
    {
        var variable = Sav.Read(Sav.Fixture("survey.sav")).Variable("satisfaction");
        var copy = new SpssVariable(variable) { Name = "rating", Label = "Rating" };
        Assert.Equal(("rating", "Rating", variable.Level, variable.Format), (copy.Name, copy.Label, copy.Level, copy.Format));
        Assert.Equal((variable.Codes, variable.ReasonColumn, variable.HasDuplicateLabels), (copy.Codes, copy.ReasonColumn, copy.HasDuplicateLabels));
        Assert.True(new SpssVariable(variable) { Codes = [new(1, "A"), new(2, "A")] }.HasDuplicateLabels);
    }

    [Fact]
    public async Task StopsWhenCancelled()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        using var stream = new MemoryStream();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpssFrames.WriteAsync(stream, WrittenFile.Create(), source.Token));
        Assert.Equal(0, stream.Length);
    }

    private static SpssDataset Column<T>(params T[] values) where T : IEquatable<T> => new([ReadOnlySeries.Create(values, "n")]);

    private static SpssDataset Described<T>(T[] values, SpssVariable variable) where T : IEquatable<T> => new([ReadOnlySeries.Create(values, "n")], [variable]);

    private static SpssDataset WithReasons(SpssVariable variable, double value, NaValue<string> reason) =>
        new([ReadOnlySeries.Create([value], "n"), ReadOnlySeries.Create([reason], "why")], [variable]);

    private static object?[] WriteAndRead(ReadOnlySeries column)
    {
        ReadOnlyDataFrame frame = [column];
        return Sav.Values(Sav.Read(Sav.Write(new(frame.RenameColumn(0, "n")))).Frame[0]);
    }

    private static void Refuses(SpssDataset data, string message)
    {
        using var stream = new MemoryStream();
        Assert.Contains(message, Assert.Throws<ArgumentException>(() => SpssFrames.Write(stream, data)).Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }
}
