// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.DataFrames.Import;

namespace Axiotypic.DataFrames.Spss.Tests;

public class FormatTests
{
    // 29 February 2024 is 13,928,544,000 seconds after 14 October 1582: 161,210 days of 86,400 seconds.
    private const double LeapDay = 161_210 * 86_400.0;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsBothByteOrders(bool bigEndian)
    {
        var data = new SavBuilder(bigEndian) { Rows = 2, Weight = 1, Label = "Clinic" }
            .Variable("N").Variable("T", 10).Variable("D", format: SavBuilder.DateFormat).Variable("M", format: SavBuilder.DateTimeFormat)
            .CharacterCode(1252)
            .Int32(7, 11, 4, 12, 2, 8, 0, 1, 8, 0, 3, 8, 0, 9, 8, 0)
            .Extension(13, "N=number\tT=text")
            .EndOfDictionary()
            .Double(1.5).Text("na\u00efve", 16).Double(LeapDay, LeapDay + 1.25)
            .Double(-double.MaxValue).Text("", 16).Double(-double.MaxValue, -double.MaxValue)
            .Read();
        Assert.Equal("Clinic", data.Label);
        Assert.Equal("number", data.WeightColumn);
        Assert.Equal([1.5, null], Sav.Values(data, "number"));
        Assert.Equal(["naïve", ""], Sav.Values(data, "text"));
        Assert.Equal(["2024-02-29", null], Sav.Values(data, "D"));
        Assert.Equal(["2024-02-29T00:00:01.25", null], Sav.Values(data, "M"));
        Assert.Equal(
            [SpssMeasurementLevel.Ordinal, SpssMeasurementLevel.Nominal, SpssMeasurementLevel.Scale, SpssMeasurementLevel.Unknown],
            data.Variables.Select(variable => variable.Level));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsEveryKindOfCompressedCell(bool bigEndian)
    {
        // Codes 1 to 251 stand for -99 to 151. Code 0 fills space, and code 252 ends the file.
        var data = new SavBuilder(bigEndian) { Compression = 1 }
            .Variable("N").Variable("T", 8).EndOfDictionary()
            .Bytes(1, 254, 251, 0, 253, 255, 253, 253).Text("abc", 8).Text("last", 8).Double(0.1)
            .Bytes(100, 100, 254, 252, 0, 0, 0, 0)
            .Read();
        Assert.Equal([-99.0, 151.0, null, 0.1, 0.0], Sav.Values(data, "N"));
        Assert.Equal(["", "abc", "last", "", ""], Sav.Values(data, "T"));
    }

    [Fact]
    public void UsesTheCodeForMissingThatTheFileGives()
    {
        var data = new SavBuilder { Rows = 2 }.Variable("N").Int32(7, 4, 8, 3).Double(-1, 9, -9).EndOfDictionary()
            .Double(-1, -double.MaxValue).Read();
        Assert.Equal([null, -double.MaxValue], Sav.Values(data, "N"));
    }

    [Theory]
    [InlineData(-1, 5, "2024-02-28")]
    [InlineData(0, 11, "2024-02-29")]
    public void RefusesADateWithATimeRatherThanDropTheTime(int days, int seconds, string day)
    {
        double value = LeapDay + (days * 86_400);
        var file = new SavBuilder { Rows = 2 }.Variable("D", format: SavBuilder.DateFormat).EndOfDictionary();
        var error = Assert.Throws<FrameImportException>(() => file.Double(value, value + seconds).Read());
        Assert.Equal((1, 0, "D", FrameImportReason.InvalidFormat),
            (error.Issue.RecordIndex, error.Issue.InputColumn, error.Issue.Column, error.Issue.Reason));
        Assert.Equal(typeof(DateOnly), error.Issue.ExpectedType);
        var whole = new SavBuilder { Rows = 1 }.Variable("D", format: SavBuilder.DateFormat).EndOfDictionary().Double(value).Read();
        Assert.Equal([day], Sav.Values(whole, "D"));
    }

    // pyreadstat 1.3.9 always drops the time, and gives these dates for these values.
    [Fact]
    public void DropsTheTimeFromADateOnlyIfTheCallerAsks()
    {
        var file = new SavBuilder { Rows = 4 }.Variable("D", format: SavBuilder.DateFormat)
            .Variable("M", format: SavBuilder.DateTimeFormat).EndOfDictionary();
        foreach (double value in (double[])[LeapDay, LeapDay + 1, LeapDay + 86_399, -double.MaxValue])
        {
            _ = file.Double(value, value);
        }

        Assert.Throws<FrameImportException>(() => file.Read());
        var data = file.Read(new() { DropTimeFromDates = true });
        Assert.Equal(["2024-02-29", "2024-02-29", "2024-02-29", null], Sav.Values(data, "D"));
        Assert.Equal(["2024-02-29T00:00:00", "2024-02-29T00:00:01", "2024-02-29T23:59:59", null], Sav.Values(data, "M"));
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(1e300)]
    [InlineData(300_000_000_000.0)]
    [InlineData(-60_000_000_000.0)]
    public void RefusesADateThatDotNetCannotHold(double seconds)
    {
        foreach (int format in (int[])[SavBuilder.DateFormat, SavBuilder.DateTimeFormat])
        {
            var error = Assert.Throws<FrameImportException>(() =>
                new SavBuilder { Rows = 2 }.Variable("D", format: format).EndOfDictionary().Double(LeapDay, seconds)
                    .Read(new() { DropTimeFromDates = true }));
            Assert.Equal((1, "D", FrameImportReason.OutOfRange), (error.Issue.RecordIndex, error.Issue.Column, error.Issue.Reason));
        }
    }

    // Rounding to the ticks of .NET would move the first three times to the midnight after them. The days follow from the start
    // of the calendar, 14 October 1582.
    [Theory]
    [InlineData(2 * 86_400.0, "1582-10-15")]
    [InlineData(0.0, "1582-10-13")]
    [InlineData(-86_400.0, "1582-10-12")]
    [InlineData(LeapDay, "2024-02-28")]
    public void KeepsATimeJustBeforeMidnightInItsOwnDay(double midnight, string expected)
    {
        var file = new SavBuilder { Rows = 1 }.Variable("D", format: SavBuilder.DateFormat).EndOfDictionary()
            .Double(Math.BitDecrement(midnight));
        Assert.Equal([expected], Sav.Values(file.Read(new() { DropTimeFromDates = true }), "D"));
        var error = Assert.Throws<FrameImportException>(() => file.Read());
        Assert.Equal(FrameImportReason.InvalidFormat, error.Issue.Reason);
    }

    // DATE11, with a value in the byte that the format does not use. pyreadstat 1.3.9 gives this date for both.
    [Theory]
    [InlineData(SavBuilder.DateFormat | (1 << 24))]
    [InlineData(SavBuilder.DateFormat | int.MinValue)]
    public void IgnoresTheUnusedByteOfAFormat(int format)
    {
        var data = new SavBuilder { Rows = 1 }.Variable("D", format: format).EndOfDictionary().Double(LeapDay).Read();
        Assert.Equal("DATE11", data.Variable("D").Format);
        Assert.Equal(["2024-02-29"], Sav.Values(data, "D"));
    }

    // PSPP 2.0.0 stores this value if a program enters the full date and then gives the variable the format MOYR8.
    [Fact]
    public void KeepsTheDayOfADateThatTheFileShowsAsAMonth()
    {
        var data = new SavBuilder { Rows = 1 }.Variable("D", format: SavBuilder.MonthFormat).EndOfDictionary().Double(LeapDay).Read();
        Assert.Equal("MOYR8", data.Variable("D").Format);
        Assert.Equal(["2024-02-29"], Sav.Values(data, "D"));
    }

    // pyreadstat 1.3.9 gives the same labels for the same bytes.
    [Theory]
    [InlineData("Age", "Age")]
    [InlineData("Age  ", "Age")]
    [InlineData("Age\0\0\0", "Age")]
    [InlineData(" Age", " Age")]
    [InlineData("    ", null)]
    [InlineData("", null)]
    public void LeavesOutThePaddingOfALabel(string label, string? expected)
    {
        var data = new SavBuilder { Rows = 0 }.Variable("N", label: label).EndOfDictionary().Read();
        Assert.Equal(expected, data.Variable("N").Label);
    }

    [Fact]
    public void ReadsAFileWithNoRows()
    {
        var data = new SavBuilder { Rows = 0 }.Variable("N").Variable("T", 3).EndOfDictionary().Read();
        Assert.Equal((0, 2), (data.Frame.RowCount, data.Frame.ColumnCount));
        Assert.IsType<ReadOnlySeries<double>>(data.Frame["N"], exactMatch: false);
        Assert.IsType<ReadOnlySeries<string>>(data.Frame["T"], exactMatch: false);
    }

    // Two variables take part in one text here, and the letter on the border has one byte in each.
    [Fact]
    public void JoinsATextOfMoreThan255Bytes()
    {
        string text = new string('x', 254) + "é" + new string('y', 44);
        var bytes = Encoding.UTF8.GetBytes(text);
        var file = new SavBuilder { Rows = 1 }.Variable("LONG", 255).Variable("LONG0", 48).Variable("N")
            .CharacterCode(65001).Extension(14, "LONG=00300\0\t").Extension(13, "LONG=answer\tN=next").EndOfDictionary()
            .Bytes(bytes.AsSpan(..255)).Text("", 1).Bytes(bytes.AsSpan(255..)).Text("", 3).Double(7);
        var data = file.Read();
        Assert.Equal(["answer", "next"], data.Variables.Select(variable => variable.Name));
        Assert.Equal("A300", data.Variable("answer").Format);
        Assert.Equal([text], Sav.Values(data, "answer"));
        Assert.Equal([7.0], Sav.Values(data, "next"));
    }

    // The last part needs 6 bytes. Some versions of SPSS write 8 there, which is a whole cell.
    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    public void ReadsALongTextWhoseLastPartFillsItsCell(int lastWidth)
    {
        string text = new string('x', 255) + "end";
        var data = new SavBuilder { Rows = 1 }.Variable("T", 255).Variable("T0", lastWidth).Variable("N").Extension(14, "T=00258")
            .EndOfDictionary().Text(text[..255], 256).Text("end", 8).Double(7).Read();
        Assert.Equal([text], Sav.Values(data, "T"));
        Assert.Equal([7.0], Sav.Values(data, "N"));
    }

    [Fact]
    public void FindsAVariableByNameOrColumn()
    {
        var data = Sav.Read(Sav.Fixture("survey.sav"));
        Assert.Equal("DATE11", data.Variable("visit").Format);
        Assert.Same(data.Variable("visit"), data.Variable(Col.Named<NaValue<DateOnly>>("visit")));
        Assert.Throws<ArgumentException>(() => data.Variable("Visit"));
        Assert.Throws<ArgumentNullException>(() => data.Variable((string)null!));
        Assert.Throws<ArgumentNullException>(() => data.Variable((ColumnRef)null!));
    }
}
