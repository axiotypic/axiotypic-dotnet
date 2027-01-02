// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Import;
using Axiotypic.Testing;

namespace Axiotypic.DataFrames.Spss.Tests;

// Codes with a label, and codes that mean a missing answer.
public class CodeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavesMissingCodesOutOfAMeanAndGivesTheReasons(bool bigEndian)
    {
        var data = Survey(bigEndian).Read();
        var answers = data.Frame.Column(Col.Named<double>("Q"));
        var means = data.Frame.GroupByColumns(Col.Named<double>("AFTER")).Summarize(Col.Named<double>("Q").Mean(MissingValueHandling.Omit).As("mean"));
        Assert.Equal([3.0], Sav.Values(means["mean"]!));
        Assert.Equal(2, answers.Count(double.IsNaN));
        Assert.Equal([null, null, "Don't know", "Refused"], Sav.Values(data, "Q_reason"));
        Assert.Equal("Good", answers.ValueLabels![5]);
        Assert.Equal(["Q", "Q_reason", "AFTER"], data.Frame.Select(column => column.Name));
        Assert.Equal(["Q", "AFTER"], data.Variables.Select(variable => variable.Name));
        Assert.Equal("Q_reason", data.Variable("Q").ReasonColumn);
        Assert.Null(data.Variable("AFTER").ReasonColumn);
        Assert.Equal([(1.0, "Bad", false), (5.0, "Good", false), (98.0, "Don't know", true), (99.0, "Refused", true)],
            data.Variable("Q").Codes.Select(code => (code.Value.ToFloat64(), code.Label, code.IsMissing)));
        Assert.Empty(data.Variable("AFTER").Codes);
    }

    [Fact]
    public void VariablesCannotBeReplacedThroughTheCollection()
    {
        var data = Survey().Read();
        if (data.Variables is System.Collections.ICollection collection)
        {
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        }

        if (data.Variables is IList<SpssVariable> list)
        {
            Assert.Throws<NotSupportedException>(() => list[0] = list[1]);
        }

        Assert.Same(data.Variable("Q"), data.Variables[0]);
    }

    [Fact]
    public void OmittingReasonsDoesNotBuildTextForEveryNumberInAMissingRange()
    {
        const int Count = 16_384;
        var bytes = new SavBuilder { Rows = Count }.WithMissing("Q", -2).Double(0, Count - 1)
            .EndOfDictionary().Double([.. Enumerable.Range(0, Count).Select(i => (double)i)]).ToArray();
        var options = new SpssOptions { MissingCodeHandling = SpssMissingCodeHandling.OmitReasons };
        var data = Sav.Read(bytes, options);
        Assert.Single(data.Frame);
        Assert.Equal(Count, data.Frame.Column<double>("Q").Count(double.IsNaN));

        // The input buffer and the output doubles take about 256 KiB together.
        long start = AllocationCounter.Start();
        var copy = Sav.Read(bytes, options);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.InRange(allocated, 0, 1_000_000);
        Assert.Equal(Count, copy.Frame.RowCount);
    }

    [Fact]
    public void KeepsOrOmitsWhatTheCallerAsks()
    {
        var omitted = Survey().Read(new() { MissingCodeHandling = SpssMissingCodeHandling.OmitReasons });
        Assert.Equal([1.0, 5.0, null, null], Sav.Values(omitted, "Q"));
        Assert.Equal(2, omitted.Frame.ColumnCount);
        Assert.Null(omitted.Variable("Q").ReasonColumn);

        var kept = Survey().Read(new() { MissingCodeHandling = SpssMissingCodeHandling.Keep });
        Assert.Equal([1.0, 5.0, 98.0, 99.0], Sav.Values(kept, "Q"));
        Assert.Equal(2, kept.Frame.ColumnCount);
        Assert.Null(kept.Variable("Q").ReasonColumn);
        Assert.Equal("Refused", kept.Frame.Column(Col.Named<double>("Q")).ValueLabels![99]);
        Assert.Equal(2, kept.Variable("Q").Codes.Count(code => code.IsMissing));
    }

    [Fact]
    public void NamesTheColumnOfReasonsWithTheSuffix()
    {
        var file = new SavBuilder { Rows = 0 }.WithMissing("Q", 1).Double(9).Variable("R").Extension(13, "Q=q\tR=q_reason").EndOfDictionary();
        var error = Assert.Throws<ArgumentException>(() => file.Read());
        Assert.Equal("options", error.ParamName);
        Assert.Contains("'q_reason'", error.Message, StringComparison.Ordinal);
        Assert.Contains("SpssOptions.ReasonSuffix", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => file.Read(new() { ReasonSuffix = "" }));
        Assert.Equal(["q", "q (why)", "q_reason"],
            file.Read(new() { ReasonSuffix = " (why)" }).Frame.Select(column => column.Name));

        // Without a column of reasons, the names do not clash.
        Assert.Equal(2, file.Read(new() { MissingCodeHandling = SpssMissingCodeHandling.OmitReasons }).Frame.ColumnCount);
        Assert.Equal(2, file.Read(new() { MissingCodeHandling = SpssMissingCodeHandling.Keep }).Frame.ColumnCount);
    }

    [Fact]
    public void RefusesOptionsThatAreNotValid()
    {
        Assert.Throws<ArgumentNullException>("ReasonSuffix", () => Survey().Read(new() { ReasonSuffix = null! }));
        Assert.Throws<ArgumentOutOfRangeException>("MissingCodeHandling", () => Survey().Read(new() { MissingCodeHandling = (SpssMissingCodeHandling)3 }));
    }

    // Older files use the second most negative number for LOWEST and the most negative for no answer.
    [Fact]
    public void IncludesBothEndsOfARange()
    {
        double lowest = Math.BitIncrement(-double.MaxValue);
        var data = new SavBuilder { Rows = 4 }
            .WithMissing("A", -2).Double(900, 999)
            .WithMissing("B", -3).Double(lowest, -1, 7.5)
            .WithMissing("C", -2).Double(97, double.MaxValue)
            .Labels([1], (999, "Not recorded"), (3, "Three"))
            .EndOfDictionary()
            .Double(900, -1, 97)
            .Double(999, 7.5, 1e300)
            .Double(899.5, -0.5, 96)
            .Double(-double.MaxValue, -double.MaxValue, -double.MaxValue)
            .Read();
        Assert.Equal([null, null, 899.5, null], Sav.Values(data, "A"));
        Assert.Equal(["900", "Not recorded", null, null], Sav.Values(data, "A_reason"));
        Assert.Equal([null, null, -0.5, null], Sav.Values(data, "B"));
        Assert.Equal(["-1", "7.5", null, null], Sav.Values(data, "B_reason"));
        Assert.Equal([null, null, 96.0, null], Sav.Values(data, "C"));
        Assert.Equal(["97", "1E+300", null, null], Sav.Values(data, "C_reason"));
        Assert.Equal(new SpssMissingRange(900, 999), data.Variable("A").MissingRange);
        Assert.Equal(new SpssMissingRange(double.NegativeInfinity, -1), data.Variable("B").MissingRange);
        Assert.Equal(new SpssMissingRange(97, double.PositiveInfinity), data.Variable("C").MissingRange);
        Assert.Equal([(999.0, true), (3.0, false)], data.Variable("A").Codes.Select(code => (code.Value.ToFloat64(), code.IsMissing)));
        Assert.Equal((7.5, null, true), Assert.Single(data.Variable("B").Codes.Select(code => (code.Value.ToFloat64(), code.Label, code.IsMissing))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileCanSpecifyTheOpenEndsOfMissingRanges(bool bigEndian)
    {
        var data = new SavBuilder(bigEndian) { Rows = 2 }
            .WithMissing("A", -2).Double(-9, -2)
            .WithMissing("B", -2).Double(2, 9)
            .WithMissing("C", -2).Double(-8, 8)
            .Int32(7, 4, 8, 3).Double(-99, 9, -9)
            .EndOfDictionary()
            .Double(-10, 10, 10)
            .Double(0, 0, 0)
            .Read();

        Assert.Equal(new SpssMissingRange(double.NegativeInfinity, -2), data.Variable("A").MissingRange);
        Assert.Equal(new SpssMissingRange(2, double.PositiveInfinity), data.Variable("B").MissingRange);
        Assert.Equal(new SpssMissingRange(-8, 8), data.Variable("C").MissingRange);
        Assert.Equal([null, 0.0], Sav.Values(data, "A"));
        Assert.Equal([null, 0.0], Sav.Values(data, "B"));
        Assert.Equal([10.0, null], Sav.Values(data, "C"));
        Assert.Equal(["-10", null], Sav.Values(data, "A_reason"));
        Assert.Equal(["10", null], Sav.Values(data, "B_reason"));
    }

    [Fact]
    public void ReadsTheCodesOfShortAndLongTexts()
    {
        var file = new SavBuilder { Rows = 3 }
            .WithMissing("S", 2, width: 3).Text("ref", 8).Text("", 8)
            .Variable("T", 20)
            .TextLabels([1], ("ref", "Refused"), ("yes", "Yes"))
            .Extension(21, record => record.LongLabels("T", 20, ("refused", "Would not say"), ("refused to say why", "Longer")))
            .Extension(22, record => record.LongMissing("T", "refused", "do not k"))
            .EndOfDictionary()
            .Text("ref", 8).Text("refused", 24)
            .Text("yes", 8).Text("refused to say why", 24)
            .Text("", 8).Text("do not know", 24);
        var data = file.Read();
        Assert.Equal([null, "yes", null], Sav.Values(data, "S"));
        Assert.Equal(["Refused", null, ""], Sav.Values(data, "S_reason"));

        // Only the first 8 bytes of a code count, and the rest of the cell must then be empty.
        Assert.Equal([null, "refused to say why", "do not know"], Sav.Values(data, "T"));
        Assert.Equal(["Would not say", null, null], Sav.Values(data, "T_reason"));
        Assert.Equal("Longer", data.Frame.Column(Col.Named<NaValue<string>>("T")).ValueLabels!["refused to say why"]);
        Assert.Equal([("refused", "Would not say", true), ("refused to say why", "Longer", false), ("do not k", null, true)],
            data.Variable("T").Codes.Select(code => (code.Value.ToString(), code.Label, code.IsMissing)));

        // A column of texts that keeps its codes has no missing values.
        var kept = file.Read(new() { MissingCodeHandling = SpssMissingCodeHandling.Keep }).Frame;
        Assert.Equal("Yes", kept.Column(Col.Named<string>("S")).ValueLabels!["yes"]);
        Assert.Equal(["ref", "yes", ""], kept.Column(Col.Named<string>("S")));
    }

    // A text of more than 255 bytes has one set of codes, although the file stores it as several variables.
    [Fact]
    public void ReadsTheCodesOfATextInSeveralParts()
    {
        var data = new SavBuilder { Rows = 2 }.Variable("T", 255).Variable("T0", 48).Extension(14, "T=00300").Extension(13, "T=comment")
            .Extension(21, record => record.LongLabels("comment", 300, ("none", "No comment")))
            .Extension(22, record => record.LongMissing("comment", "none"))
            .EndOfDictionary().Text("none", 304).Text("none", 256).Text("x", 48).Read();
        Assert.Equal(["No comment", null], Sav.Values(data, "comment_reason"));
        Assert.Equal([null, "none" + new string(' ', 251) + "x"], Sav.Values(data, "comment"));
    }

    // Old versions of PSPP repeat the length before each code but the first.
    [Fact]
    public void ReadsLongCodesWithARepeatedLength()
    {
        var data = new SavBuilder { Rows = 1 }.Variable("T", 9)
            .Extension(22, record => record.Int32(1).Text("T", 1).Bytes(3).Int32(8).Text("a", 8).Int32(8).Text("b", 8).Int32(8).Text("c", 8))
            .EndOfDictionary().Text("c", 16).Read();
        Assert.Equal(["a", "b", "c"], data.Variable("T").Codes.Select(code => code.Value.ToString()));
        Assert.Equal(["c"], Sav.Values(data, "T_reason"));
    }

    [Fact]
    public void ReadsAFileWhereTwoCodesShareALabel()
    {
        var data = new SavBuilder { Rows = 2 }.WithMissing("Q", 2).Double(98, 99).Labels([1], (1, "Yes"), (98, "Missing"), (99, "Missing"))
            .EndOfDictionary().Double(1, 99).Read();
        var variable = data.Variable("Q");
        Assert.True(variable.HasDuplicateLabels);
        Assert.Empty(data.Frame.Column(Col.Named<double>("Q")).ValueLabels!);
        Assert.Equal([(1.0, "Yes"), (98.0, "Missing"), (99.0, "Missing")], variable.Codes.Select(code => (code.Value.ToFloat64(), code.Label)));
        Assert.Equal([null, "Missing"], Sav.Values(data, "Q_reason"));
        Assert.False(Survey().Read().Variable("Q").HasDuplicateLabels);
    }

    // SPSS itself does not write a value twice, but the PSPP manual says that ReadStat can.
    [Fact]
    public void UsesTheFirstOfTwoLabelsForOneValueAndNoEmptyLabel()
    {
        var variable = new SavBuilder { Rows = 0 }.Variable("Q").Labels([1], (1, "Yes  "), (1, "No"), (2, " "), (3, "\0"))
            .EndOfDictionary().Read().Variable("Q");
        Assert.Equal((1.0, "Yes"), Assert.Single(variable.Codes.Select(code => (code.Value.ToFloat64(), code.Label))));
        Assert.False(variable.HasDuplicateLabels);
    }

    // 99 is a time on the first day of the calendar of SPSS, so without the code the reader refuses it in a column of dates.
    [Fact]
    public void ComparesTheCodesOfADateBeforeItConvertsThem()
    {
        double day = (new DateTime(2024, 2, 29) - new DateTime(1582, 10, 14)).TotalSeconds;
        var file = new SavBuilder { Rows = 3 }
            .WithMissing("D", 2, format: SavBuilder.DateFormat).Double(99, day)
            .WithMissing("M", -2, format: SavBuilder.DateTimeFormat).Double(1e200, double.MaxValue)
            .Labels([1, 2], (99, "Not known"), (day + 86400, "Moved"), (1e250, "Far"))
            .EndOfDictionary()
            .Double(99, 1e250)
            .Double(day, 2e200)
            .Double(day + 86400, day + 1.5);
        var data = file.Read();
        Assert.Equal([null, null, "2024-03-01"], Sav.Values(data, "D"));
        Assert.Equal(["Not known", "2024-02-29", null], Sav.Values(data, "D_reason"));
        Assert.Equal([null, null, "2024-02-29T00:00:01.5"], Sav.Values(data, "M"));
        Assert.Equal(["Far", "2E+200", null], Sav.Values(data, "M_reason"));

        // Only a code that is a date can have a label in a column of dates.
        var labels = data.Frame.Column(Col.Named<NaValue<DateOnly>>("D")).ValueLabels!;
        Assert.Equal("Moved", labels[new DateOnly(2024, 3, 1)]);
        Assert.Single(labels);
        Assert.Equal([SeriesValue.FromFloat64(99), new DateOnly(2024, 3, 1), SeriesValue.FromFloat64(1e250), new DateOnly(2024, 2, 29)],
            data.Variable("D").Codes.Select(code => code.Value));
        Assert.Equal(new DateTime(2024, 3, 1), data.Variable("M").Codes[1].Value.ToDateTime());

        Assert.Equal(["Not known", "2024-02-29", null], Sav.Values(file.Read(new() { DropTimeFromDates = true }), "D_reason"));
        var error = Assert.Throws<FrameImportException>(() => file.Read(new() { MissingCodeHandling = SpssMissingCodeHandling.Keep }));
        Assert.Equal(("D", 0, FrameImportReason.InvalidFormat), (error.Issue.Column, error.Issue.RecordIndex, error.Issue.Reason));
    }

    // Both values round to one step of 100 ns, and a frame cannot hold two labels for one time.
    [Fact]
    public void ReadsLabelsOfTimesThatAreCloserThanDotNetCanTell()
    {
        var data = new SavBuilder { Rows = 0 }.Variable("M", format: SavBuilder.DateTimeFormat).Labels([1], (1, "a"), (Math.BitIncrement(1), "b"))
            .EndOfDictionary().Read();
        Assert.Equal(2, data.Variable("M").Codes.Count);
        Assert.Single(data.Frame.Column(Col.Named<NaValue<DateTime>>("M")).ValueLabels!);
    }

    // The number for no answer can have a label, but no value in the frame can.
    [Fact]
    public void ALabelForNoAnswerIsNotOnTheColumn()
    {
        var data = new SavBuilder { Rows = 1 }.Variable("Q").Labels([1], (-double.MaxValue, "No answer"), (1, "Yes"))
            .EndOfDictionary().Double(-double.MaxValue).Read();
        Assert.Equal([double.NaN, 1.0], data.Variable("Q").Codes.Select(code => code.Value.ToFloat64()));
        Assert.Single(data.Frame.Column(Col.Named<double>("Q")).ValueLabels!);
        Assert.Equal([null], Sav.Values(data, "Q"));
    }

    // Without shared labels, 2,000 columns with these 2,000 labels take more than 100 MB.
    [Fact]
    public void ColumnsThatShareLabelsShareTheirMemory()
    {
        const int Count = 2_000;
        var file = new SavBuilder { Rows = 0 };
        for (int i = 0; i < Count; i++)
        {
            _ = file.Variable($"V{i}");
        }

        byte[] bytes = file.Labels([.. Enumerable.Range(1, Count)], [.. Enumerable.Range(0, Count).Select(i => ((double)i, $"Label {i}"))])
            .EndOfDictionary().ToArray();
        long start = AllocationCounter.Start();
        var data = Sav.Read(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.InRange(allocated, 0, 10_000_000);
        Assert.Equal("Label 7", data.Frame.Column(Col.Named<double>("V1999")).ValueLabels![7]);
        Assert.Equal(Count, data.Variables[^1].Codes.Count);
    }

    [Fact]
    public void ListsTheCodesByIndex()
    {
        var codes = Survey().Read().Variable("Q").Codes;
        Assert.Equal(codes, Enumerable.Range(0, codes.Count).Select(i => codes[i]));
        Assert.Throws<ArgumentOutOfRangeException>(() => codes[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => codes[4]);
    }

    private static SavBuilder Survey(bool bigEndian = false) => new SavBuilder(bigEndian) { Rows = 4 }
        .WithMissing("Q", 2).Double(98, 99).Variable("AFTER")
        .Labels([1], (1, "Bad"), (5, "Good"), (98, "Don't know"), (99, "Refused"))
        .EndOfDictionary().Double(1, 0, 5, 0, 98, 0, 99, 0);
}
