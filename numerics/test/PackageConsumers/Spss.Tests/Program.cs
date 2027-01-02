// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Import;
using Axiotypic.DataFrames.Spss;

// The package checks also publish this program trimmed, with Native AOT and for the browser, where it must print the
// same lines. The expected values are those that pyreadstat reads from the same files. They are in survey.json, beside the
// SpssSurvey sample, and in expected.json, beside the tests of the reader.
var ct = CancellationToken.None;
var clinic = Col.Named<string>("clinic");
var satisfaction = Col.Named<double>("satisfaction");
var wait = Col.Named<double>("wait");
var visit = Col.Named<NaValue<DateOnly>>("visit");
var height = Col.Named<double>("größe");
var whyNoAnswer = Col.Named<NaValue<string>>("satisfaction_reason");
var whyNoWait = Col.Named<NaValue<string>>("wait_reason");

// The same survey with and without compression, and from a stream that is read asynchronously.
foreach (var (label, survey) in new[]
{
    ("compressed", Read("survey.sav")),
    ("uncompressed", Read("survey-uncompressed.sav")),
    ("async", await ReadAsync("survey.sav")),
})
{
    CheckSurvey(label, survey);
}

// The caller can leave out the reasons, or keep the codes as ordinary values.
var withoutReasons = Read("survey.sav", new() { MissingCodeHandling = SpssMissingCodeHandling.OmitReasons });
Require(withoutReasons.Frame.ColumnCount == 6 && withoutReasons.Variable(wait).ReasonColumn is null, "There are reasons.");
Same([1, 5, double.NaN, double.NaN, 4, 3, double.NaN], withoutReasons.Frame.Column(satisfaction), "without reasons");
var kept = Read("survey.sav", new() { MissingCodeHandling = SpssMissingCodeHandling.Keep });
Same([1, 5, 98, 99, 4, 3, double.NaN], kept.Frame.Column(satisfaction), "kept codes");
Same([12, 30.5, 950, 999, 900, 45, double.NaN], kept.Frame.Column(wait), "kept range");

// Codes of text answers. The file stores those of more than 8 bytes in records of their own.
var codes = Read("codes.sav");
Same(["yes", "no", "NA", "", "yes", "NA"], Texts(codes, "short"), "short texts");
Same(["NA", "NA", "Refused", "NA", "NA", "dk"], Texts(codes, "short_reason"), "reasons for short texts");
Same(["NA", "other", "", "refused x", "123456789", "é"], Texts(codes, "nine"), "long texts");
Same(["Would not say", "NA", "NA", "NA", "NA", "NA"], Texts(codes, "nine_reason"), "reasons for long texts");

// A frame allows a label only once in a column, so the codes that share one are beside the frame.
var same = codes.Variable("same");
Require(same.HasDuplicateLabels && codes.Frame.Column<double>("same").ValueLabels.Count == 0, "The labels must be left out.");
Same(["1 One", "97 No answer", "98 No answer"], same.Codes.Select(code => $"{code.Value} {code.Label}"), "shared labels");
var low = codes.Variable("low").MissingRange;
Require(low is { Low: double.NegativeInfinity, High: -0.5 }, "The range must have no lower end.");
Console.WriteLine("codes: texts, shared labels and an open range");

// Dates, dates with a time, and a time of day in seconds.
var moments = Read("moments.sav");
Same([new DateOnly(1582, 10, 15), NaValue<DateOnly>.Na, new DateOnly(9999, 12, 31)],
    moments.Frame.Column<NaValue<DateOnly>>("day"), "days");
Same([new DateTime(1582, 10, 15, 0, 0, 1), new DateTime(2024, 2, 29, 23, 59, 59), NaValue<DateTime>.Na],
    moments.Frame.Column<NaValue<DateTime>>("moment"), "moments");
Same([1, 86_399, double.NaN], moments.Frame.Column<double>("clock"), "clock");
Require(moments.Variable("clock").IsTime && !moments.Variable("day").IsTime, "Only the clock is a time.");
Console.WriteLine("moments: " + string.Join(", ", moments.Variables.Select(variable => variable.Format)));

// SPSS wrote this file and names windows-1252 in it. The byte 0x80 is a euro sign in that encoding, but not in Latin-1
// or UTF-8, so this shows that the program still has the table for the older encodings of Windows.
var bytes = Bytes("windows-1252.sav");
var green = bytes.AsSpan().IndexOf("green"u8);
bytes[green + 4] = 0x80;
using (var stream = new MemoryStream(bytes))
{
    var labels = SpssFrames.Read(stream).Variables[0].Codes.Select(code => code.Label);
    Same(["red", "gree€", "blue"], labels.Take(3), "Windows encoding");
    Console.WriteLine($"windows-1252: {string.Join(", ", labels.Take(3))}");
}

// Write each file, and read the same values and descriptions again. The two codes with one label need their numbers.
foreach (var name in new[] { "survey.sav", "codes.sav", "moments.sav" })
{
    var keep = new SpssOptions { MissingCodeHandling = name == "codes.sav" ? SpssMissingCodeHandling.Keep : SpssMissingCodeHandling.AddReasons };
    var before = Read(name, keep);
    using var stream = new MemoryStream();
    await SpssFrames.WriteAsync(stream, before, ct);
    stream.Position = 0;
    var after = SpssFrames.Read(stream, keep);
    Same([.. before.Frame.Select(column => column.Name)], after.Frame.Select(column => column.Name), $"{name}, written names");
    for (var i = 0; i < before.Frame.ColumnCount; i++)
    {
        Same([.. Cells(before.Frame[i])], Cells(after.Frame[i]), $"{name}, written {before.Frame[i].Name}");
    }

    Same([.. before.Variables.Select(Describe)], after.Variables.Select(Describe), $"{name}, written descriptions");
    Console.WriteLine($"written: {name}, {after.Frame.RowCount} rows and {after.Variables.Sum(variable => variable.Codes.Count)} codes");
}

using (var stream = new MemoryStream())
{
    var unnamed = new SpssDataset(ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1.0], "two words")));
    Console.WriteLine($"refused: {Throws<ArgumentException>(() => SpssFrames.Write(stream, unnamed)).Message}");
    Require(stream.Length == 0, "The writer must check before it writes.");
}

// Every shorter copy of the file is refused, and never looks complete.
var whole = Bytes("survey.sav");
for (var length = 0; length < whole.Length; length++)
{
    using var stream = new MemoryStream(whole, 0, length);
    _ = Throws<InvalidDataException>(() => SpssFrames.Read(stream));
}

Console.WriteLine($"cut short: {whole.Length} lengths refused");
using (var stream = new MemoryStream([.. "$FL3"u8, .. whole.AsSpan(4)]))
{
    Console.WriteLine($".zsav: {Throws<NotSupportedException>(() => SpssFrames.Read(stream)).Message}");
}

using (var stream = new MemoryStream(whole))
{
    var options = new SpssOptions { Limits = new FrameImportOptions { MaxRows = 6 } };
    Console.WriteLine($"6 rows: {Throws<InvalidOperationException>(() => SpssFrames.Read(stream, options)).Message}");
}

void CheckSurvey(string label, SpssDataset survey)
{
    var frame = survey.Frame;
    Require(survey.Label == "Clinic survey" && survey.WeightColumn is null, $"{label}: the title or weight differs.");
    Same(["respondent", "clinic", "satisfaction", "satisfaction_reason", "wait", "wait_reason", "visit", "größe"],
        frame.Select(series => series.Name), $"{label}, names");
    Same(["A", "A", "A", "A", "B", "B", "B"], frame.Column(clinic), $"{label}, clinic");
    Same([1, 5, double.NaN, double.NaN, 4, 3, double.NaN], frame.Column(satisfaction), $"{label}, satisfaction");
    Same([12, 30.5, double.NaN, double.NaN, double.NaN, 45, double.NaN], frame.Column(wait), $"{label}, wait");
    Same([171, 160.5, 182, double.NaN, 158, 165, 177], frame.Column(height), $"{label}, height");
    Same([new DateOnly(2024, 2, 29), new DateOnly(2024, 3, 1), NaValue<DateOnly>.Na, new DateOnly(2024, 3, 4),
        new DateOnly(2024, 3, 5), new DateOnly(2024, 3, 6), new DateOnly(2024, 3, 7)], frame.Column(visit), $"{label}, visit");

    // The code 900 has no label, so its reason is the code. The last person left both questions blank, for no reason.
    Same(["NA", "NA", "Don't know", "Refused", "NA", "NA", "NA"], Texts(survey, whyNoAnswer.Name), $"{label}, no answer");
    Same(["NA", "NA", "Left before being seen", "Not recorded", "900", "NA", "NA"], Texts(survey, whyNoWait.Name), $"{label}, no wait");

    var question = survey.Variable(satisfaction);
    Require(question is { Label: "How satisfied were you with your visit?", Level: SpssMeasurementLevel.Ordinal, Format: "F8.2" }
        && question.ReasonColumn == whyNoAnswer.Name && !question.HasDuplicateLabels, $"{label}: the question differs.");
    Same([98, 99], question.Codes.Where(code => code.IsMissing).Select(code => code.Value.ToFloat64()), $"{label}, missing codes");
    Require(frame.Column(satisfaction).ValueLabels[1] == "Very poor", $"{label}: the frame has no labels.");
    Require(survey.Variable(wait).MissingRange == new SpssMissingRange(900, 999), $"{label}: the range differs.");

    // Clinic A answered 1, 5, 98 and 99. With the codes as numbers, its mean would be 50.75.
    var means = frame.GroupByColumns(clinic).Summarize(
        Rows.Count().As("people"), satisfaction.Mean(MissingValueHandling.Omit).As("mean"));
    Same([4, 3], means.Column<int>("people"), $"{label}, people");
    Same([3, 3.5], means.Column<double>("mean"), $"{label}, means");
    var reasons = frame.FilterRows(whyNoAnswer.IsPresent()).GroupByColumns(whyNoAnswer).Summarize(Rows.Count().As("people"));
    Same([1, 1], reasons.Column<int>("people"), $"{label}, people with a reason");
    var lines = Enumerable.Range(0, means.RowCount).Select(i => string.Create(CultureInfo.InvariantCulture,
        $"{means.Column(clinic)[i]} {means.Column<int>("people")[i]} people, mean {means.Column<double>("mean")[i]:F6}"));
    Console.WriteLine($"{label}: {string.Join("; ", lines)}; reasons {string.Join(", ", reasons.Column(whyNoAnswer))}");
}

static SpssDataset Read(string name, SpssOptions? options = null)
{
    using var stream = new MemoryStream(Bytes(name));
    var data = SpssFrames.Read(stream, options);
    Require(stream.CanRead, "The caller owns the stream.");
    return data;
}

async Task<SpssDataset> ReadAsync(string name)
{
    using var stream = new MemoryStream(Bytes(name));
    return await SpssFrames.ReadAsync(stream, ct);
}

static byte[] Bytes(string name)
{
    using var source = typeof(Program).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"The program has no {name}.");
    using var copy = new MemoryStream();
    source.CopyTo(copy);
    return copy.ToArray();
}

static IEnumerable<string> Cells(ReadOnlySeries column) =>
    Enumerable.Range(0, column.Length).Select(row => column.GetValue(row).ToString());

static string Describe(SpssVariable variable) => string.Create(CultureInfo.InvariantCulture,
    $"{variable.Name}|{variable.Label}|{variable.Level}|{variable.Format}|{variable.MissingRange}|{variable.ReasonColumn}|{string.Join(',', variable.Codes.Select(code => $"{code.Value}={code.Label} {code.IsMissing}").Order(StringComparer.Ordinal))}");

static IEnumerable<string> Texts(SpssDataset data, string name) =>
    data.Frame.Column<NaValue<string>>(name).Select(text => text.IsNa ? "NA" : text.Value);

// SequenceEqual treats two missing numbers as equal, and == does not.
static void Same<T>(T[] expected, IEnumerable<T> found, string label) =>
    Require(found.SequenceEqual(expected), $"{label}: expected {string.Join(", ", expected)}, found {string.Join(", ", found)}.");

static TException Throws<TException>(Action action) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException exception)
    {
        return exception;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
