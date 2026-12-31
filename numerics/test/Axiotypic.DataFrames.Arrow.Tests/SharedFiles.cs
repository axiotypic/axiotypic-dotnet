// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames.Spss;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Arrow.Tests;

/// <summary>
/// The frames of the files that the tests of .NET and of axiotypic-python both read. To write the files again, run
/// numerics/eng/WriteSharedFiles.cs. All of the data is invented.
/// </summary>
internal static class SharedFiles
{
    private static readonly DateTime s_leapDay = new(2024, 2, 29, 9, 30, 0, DateTimeKind.Utc);

    /// <summary>Creates the frame of a file.</summary>
    /// <param name="name">The name of the file, without its extension.</param>
    /// <param name="surveyPath">The path of the SPSS file that the survey comes from.</param>
    public static ReadOnlyDataFrame Create(string name, string surveyPath) => name switch
    {
        "survey" => ReadSurvey(surveyPath),
        "typed" => CreateTyped(),
        "empty" => CreateTyped().TakeRows([]),
        "precise" => CreatePrecise(),
        _ => throw new ArgumentException($"No shared file has the name '{name}'.", nameof(name))
    };

    // Seven replies, with a column of reasons for missing answers.
    private static ReadOnlyDataFrame ReadSurvey(string path)
    {
        using var file = File.OpenRead(path);
        return SpssFrames.Read(file).Frame;
    }

    // One column of each kind that can have labels. The second row is missing in every column that allows it.
    private static ReadOnlyDataFrame CreateTyped()
    {
        var (leapDay, later) = (s_leapDay, s_leapDay.AddDays(1));
        return
        [
            new ReadOnlySeries<int>([3, 1, 2], "row"),
            // The labels are not in the order of the codes, no row has 4 or 2, and the missing answer has a label.
            new ReadOnlySeries<NaInt<int>>([5, NaInt<int>.Na, 1], "often", null,
                [new(5, "Always"), new(4, "Often"), new(1, "Never"), new(2, "Rarely"), new(NaInt<int>.Na, "Not asked")]),
            new ReadOnlySeries<NaValue<string>>(["high", default, "low"], "grade",
                ReadOnlyCategorySet.CreateOrdered<NaValue<string>>("low", "medium", "high", "top"),
                [new("top", "Best"), new("low", "Below target"), new("medium", "On target"), new("high", "Above target")]),
            // Ordered numbers without labels.
            new ReadOnlySeries<NaInt<int>>([20, NaInt<int>.Na, 10], "band",
                ReadOnlyCategorySet.CreateOrdered<NaInt<int>>(10, 20, 30)),
            new ReadOnlySeries<NaValue<string>>(["n", default, "y"], "consent", null, [new("y", "Yes"), new("n", "No")]),
            // Blank text is not a missing answer.
            new ReadOnlySeries<NaValue<string>>(["", default, "seen"], "note"),
            new ReadOnlySeries<NaValue<bool>>([true, default, false], "member", null,
                [new(true, "Member"), new(false, "Guest")]),
            new ReadOnlySeries<double>([1.5, double.NaN, double.PositiveInfinity], "score", null,
                [new(1.5, "Lowest"), new(double.PositiveInfinity, "Off the scale")]),
            // 0.1 has another value in 32 bits than in 64.
            new ReadOnlySeries<float>([0.1f, float.NaN, 0.2f], "rate", null, [new(0.1f, "Tenth"), new(0.2f, "Fifth")]),
            new ReadOnlySeries<NaValue<decimal>>([1.20m, default, -0.05m], "amount", null,
                [new(1.20m, "Fee"), new(-0.05m, "Refund")]),
            new ReadOnlySeries<NaValue<DateOnly>>([DateOnly.FromDateTime(leapDay), default, DateOnly.FromDateTime(later)],
                "visit", null, [new(DateOnly.FromDateTime(leapDay), "Leap day"), new(DateOnly.FromDateTime(later), "Next day")]),
            new ReadOnlySeries<NaValue<DateTime>>([leapDay, default, later], "start", null,
                [new(leapDay, "First session"), new(later, "Second session")]),
            new ReadOnlySeries<NaValue<DateTimeOffset>>([Abroad(leapDay), default, Abroad(later)], "arrival", null,
                [new(Abroad(leapDay), "First arrival"), new(Abroad(later), "Second arrival")]),
            new ReadOnlySeries<NaInt<DateTime64>>([new DateTime64(leapDay), NaInt<DateTime64>.Na, new DateTime64(later)],
                "saved", null, [new(new DateTime64(leapDay), "First save"), new(new DateTime64(later), "Second save")]),
            // Too large for a double.
            new ReadOnlySeries<NaInt<long>>([9007199254740993, NaInt<long>.Na, 0], "large", null,
                [new(9007199254740993, "Largest"), new(0, "Zero")]),
        ];
    }

    // .NET counts time in ticks of 100 nanoseconds, and Python in microseconds. In each column, the times or the labels
    // differ by one or two ticks.
    private static ReadOnlyDataFrame CreatePrecise()
    {
        var first = s_leapDay.AddTicks(1234567);
        var second = first.AddTicks(1);
        var epoch = new DateTime(1970, 1, 1);
        var later = s_leapDay.AddDays(1);
        return
        [
            new ReadOnlySeries<NaValue<DateTime>>([first, default, second], "start", null,
                [new(first, "First"), new(second, "Second")]),
            new ReadOnlySeries<NaValue<DateTimeOffset>>([Abroad(first), default, Abroad(second)], "arrival", null,
                [new(Abroad(first), "First"), new(Abroad(second), "Second")]),
            new ReadOnlySeries<NaValue<DateTime>>([epoch.AddTicks(-1), default, epoch.AddTicks(1)], "epoch", null,
                [new(epoch.AddTicks(-1), "First"), new(epoch.AddTicks(1), "Second")]),
            // No row has the time with a seventh decimal place, so .NET writes this column in microseconds.
            new ReadOnlySeries<NaValue<DateTime>>([s_leapDay, default, later], "whole", null,
                [new(s_leapDay, "First"), new(s_leapDay.AddTicks(1), "Between"), new(later, "Second")]),
        ];
    }

    private static DateTimeOffset Abroad(DateTime time) => new DateTimeOffset(time).ToOffset(TimeSpan.FromHours(2));
}
