// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Spss;
using Axiotypic.Numerics;

// The data in Fixtures/written.sav, which the library wrote and pyreadstat read. numerics/eng/WriteSpss.cs uses this file too.
internal static class WrittenFile
{
    internal static readonly Range TimeOfWriting = 92..109;

    internal static SpssDataset Create()
    {
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([1, 5, double.NaN, double.NaN, -0.0, 151.5], "satisfaction"),
            ReadOnlySeries.Create(Texts(null, null, "Don't know", null, null, null), "satisfaction_reason"),
            ReadOnlySeries.Create([double.NaN, 12.25, double.NaN, double.NaN, double.NaN, -1e300], "waiting_time_first"),
            ReadOnlySeries.Create(Texts("950", null, "Not recorded", "-1", null, null), "why no time"),
            ReadOnlySeries.Create(new NaInt<int>[] { 0, -99, -100, 151, NaInt<int>.Na, int.MinValue }, "waiting_time_second",
                valueLabels: new ReadOnlyValueLabelCollection<NaInt<int>>([new(0, "None"), new(151, "Very long")])),
            ReadOnlySeries.Create([1L << 53, long.MinValue, 0, 1, 2, 3], "id"),
            ReadOnlySeries.Create([0.1m, 12.50m, -3m, 123456789.012345m, 0, 1], "fee"),
            ReadOnlySeries.Create([true, false, true, true, false, false], "consent"),
            ReadOnlySeries.Create(new NaValue<DateOnly>[]
            {
                new DateOnly(1582, 10, 15), new DateOnly(2024, 2, 29), NaValue<DateOnly>.Na, NaValue<DateOnly>.Na, new DateOnly(9999, 12, 31),
                new DateOnly(1970, 1, 1),
            }, "visit"),
            ReadOnlySeries.Create(Texts(null, null, "2000-01-01", null, null, null), "visit_reason"),
            ReadOnlySeries.Create([
                new DateTime(1582, 10, 15, 0, 0, 1), new DateTime(2024, 2, 29, 23, 59, 59), new DateTime(2024, 2, 29, 12, 0, 0), new DateTime(9999, 12, 31),
                new DateTime(1970, 1, 1), new DateTime(2000, 1, 1),
            ], "moment"),
            ReadOnlySeries.Create([0, 86399, 3600, double.NaN, 60, 1], "duration"),
            ReadOnlySeries.Create(["A", "", "ß", "B", "A", "漢"], "größe"),
            ReadOnlySeries.Create(["low", "high", "low", "low", "high", "low"], "band",
                categories: ReadOnlyCategorySet.CreateOrdered("low", "medium", "high")),
            ReadOnlySeries.Create(Texts("yes", null, " no", null, "", "yes"), "short"),
            ReadOnlySeries.Create(Texts(null, "Refused", null, "dk", null, null), "short_reason"),
            ReadOnlySeries.Create(Texts("a longer answer", null, "", "other", "123456789", "é"), "nine"),
            ReadOnlySeries.Create(Texts(null, "Would not say", null, null, null, null), "nine_reason"),
            ReadOnlySeries.Create([new string('z', 999) + "😀", "ab" + Repeat("😀", 240), "", new string('z', 255), new string('x', 256), "end"], "story"),
            ReadOnlySeries.Create([0.5, 1.5, 1, 1, 1, 1], "weight"));
        return new(frame, [
            new("satisfaction")
            {
                Label = "How satisfied were you with your visit?",
                Level = SpssMeasurementLevel.Ordinal,
                Format = "F3.0",
                Codes = [new(1, "Very poor"), new(5, "Very good"), new(98, "Don't know", isMissing: true), new(99, "Refused", isMissing: true)],
                ReasonColumn = "satisfaction_reason",
            },
            new("waiting_time_first")
            {
                Label = "Minutes until someone came. " + Repeat("é", 100),
                Level = SpssMeasurementLevel.Scale,
                Codes = [new(999, "Not recorded"), new(-1, isMissing: true)],
                MissingRange = new(900, double.PositiveInfinity),
                ReasonColumn = "why no time",
            },
            new("visit")
            {
                Format = "ADATE10",
                Codes = [new(SeriesValue.FromDateOnly(new(2000, 1, 1)), isMissing: true)],
                ReasonColumn = "visit_reason",
            },
            new("duration") { Format = "TIME8" },
            new("größe") { Label = "Größe", Codes = [new("A", "Klein"), new("漢", new string('l', 120))] },
            new("short")
            {
                Level = SpssMeasurementLevel.Nominal,
                Codes = [new("yes", "Yes"), new("ref", "Refused", isMissing: true), new("dk", isMissing: true)],
                ReasonColumn = "short_reason",
            },
            new("nine")
            {
                Codes = [new("refused", "Would not say", isMissing: true), new("a longer answer", "Something else"), new("a code of 21 letters!", "Unused")],
                ReasonColumn = "nine_reason",
            },
            new("story") { Format = "A2000", Codes = [new("end", "The end")] },
        ], "Clinic survey, größe", "weight");
    }

    private static NaValue<string>[] Texts(params string?[] texts) => Array.ConvertAll(texts, text => text is null ? NaValue<string>.Na : text);

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));
}
