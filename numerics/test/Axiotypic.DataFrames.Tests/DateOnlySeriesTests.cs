// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public sealed class DateOnlySeriesTests
{
    private static readonly DateOnly s_leapDay = new(2024, 2, 29);

    [Fact]
    public void TheNewTagsFollowNaDecimalAndDayZeroIsPresent()
    {
        Assert.Equal(39, (int)SeriesDataType.NaDecimal);
        Assert.Equal(40, (int)SeriesDataType.DateOnly);
        Assert.Equal(41, (int)SeriesDataType.NaDateOnly);
        Assert.Equal("\"date\"", JsonSerializer.Serialize(SeriesDataType.DateOnly));
        Assert.Equal("\"na_date\"", JsonSerializer.Serialize(SeriesDataType.NaDateOnly));

        var first = SeriesValue.FromNaDateOnly(DateOnly.MinValue);
        Assert.Equal(DateOnly.MinValue, first.ToNaDateOnly().Value);
        Assert.NotEqual(SeriesValue.FromNaDateOnly(default), first);
        Assert.NotEqual(SeriesValue.FromDateOnly(DateOnly.MinValue), first);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RowsCategoriesAndLabelsKeepTheDateAndItsType(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        var levels = CategorySet.CreateOrdered<NaValue<DateOnly>>(DateOnly.MinValue, s_leapDay, DateOnly.MaxValue);
        var dates = Series.Create<NaValue<DateOnly>>([s_leapDay, default, DateOnly.MinValue], "visit", levels);
        dates.ValueLabels.Add(s_leapDay, "leap day");
        DataFrame frame = [dates, Series.Create([DateOnly.MinValue, s_leapDay, DateOnly.MaxValue], "birthday")];

        var json = JsonSerializer.Serialize(frame, options);
        var mutable = JsonSerializer.Deserialize<DataFrame>(json, options)!;
        var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
        var visits = Assert.IsType<ReadOnlySeries<NaValue<DateOnly>>>(copy[0]);
        Assert.True(visits.Categories.IsOrdered);
        Assert.Equal<NaValue<DateOnly>>(levels, visits.Categories);
        Assert.Equal("leap day", visits.ValueLabels[s_leapDay]);
        Assert.True(mutable.Rows[1][0].ToNaDateOnly().IsNa);
        Assert.Equal(DateOnly.MinValue, copy.Rows[2][0].ToNaDateOnly().Value);
        Assert.Equal(s_leapDay, mutable.Rows[1][1].ToDateOnly());
        Assert.Equal(DateOnly.MaxValue, copy.Rows[2][1].ToDateOnly());
        Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered<NaValue<DateOnly>>(s_leapDay, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyExactDatesAreValidInTaggedJson(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        string[] invalid = ["2023-02-29", "10/01/2024", "2024-01-10T00:00:00", "2024-01-10Z", "2024-01-10+00:00",
            "NA", "2024-1-10", "2024-01-10 ", "2024-01-10\\u0000"];
        foreach (string tag in new[] { "date", "na_date" })
        {
            foreach (string text in invalid)
            {
                var cell = $$"""{"d":"{{tag}}","v":"{{text}}"}""";
                var vector = $$$"""{"vec":{"d":"{{{tag}}}","l":1,"v":["{{{text}}}"]}}""";
                Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeriesValue>(cell, options));
                Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(vector, options));
            }
        }
    }

    [Fact]
    public void MissingDatesFormOneGroupAndNeverMatchInAJoin()
    {
        var key = Col.Named<NaValue<DateOnly>>("visit");
        ReadOnlyDataFrame visits =
        [
            ReadOnlySeries.Create<NaValue<DateOnly>>([s_leapDay, default, DateOnly.MinValue, default, s_leapDay], "visit"),
            ReadOnlySeries.Create([0, 1, 2, 3, 4], "row"),
        ];
        var sorted = visits.SortRows(key.Ascending(MissingPlacement.Last));
        Assert.Equal([2, 0, 4, 1, 3], sorted.Column<int>("row").ToArray());

        var counts = visits.GroupByColumns(key).Summarize(Rows.Count());
        Assert.Equal<NaValue<DateOnly>>([s_leapDay, default, DateOnly.MinValue], counts.Column(key).ToArray());
        Assert.Equal([2, 2, 1], counts.Column<int>("count").ToArray());

        ReadOnlyDataFrame lookup =
        [
            ReadOnlySeries.Create<NaValue<DateOnly>>([DateOnly.MinValue, default, s_leapDay], "visit"),
            ReadOnlySeries.Create<NaValue<DateOnly>>([s_leapDay, DateOnly.MaxValue, DateOnly.MinValue], "next"),
        ];
        var joined = visits.JoinWithPositions(lookup, key, key, JoinKind.Left, JoinRelationship.ManyToOne, 5);
        Assert.Equal([2, -1, 0, -1, 2], joined.RightRows);
        Assert.Equal<NaValue<DateOnly>>([DateOnly.MinValue, default, s_leapDay, default, DateOnly.MinValue],
            joined.Frame.Column<NaValue<DateOnly>>("next").ToArray());
    }

    [Fact]
    public void AllowMissingKeepsDayZeroDistinctFromAnUnmatchedRow()
    {
        var day = Col.Named<DateOnly>("day");
        var next = Col.Named<DateOnly>("next");
        var dates = Series.Create([DateOnly.MinValue], "next", CategorySet.CreateOrdered(DateOnly.MinValue, s_leapDay));
        dates.ValueLabels.Add(DateOnly.MinValue, "first day");
        var left = DataFrame.Create(Series.Create([s_leapDay, DateOnly.MaxValue], "day"));
        var right = DataFrame.Create(Series.Create([s_leapDay], "day"), dates).WithColumn(next.AllowMissing());

        var joined = left.Join(right, day, day, JoinKind.Left, JoinRelationship.OneToOne, 2);
        var result = Assert.IsType<ReadOnlySeries<NaValue<DateOnly>>>(joined["next"]);
        Assert.Equal<NaValue<DateOnly>>([DateOnly.MinValue, default], result);
        Assert.True(result.IsOrdinal);
        Assert.Equal<NaValue<DateOnly>>([DateOnly.MinValue, s_leapDay], result.Categories);
        Assert.Equal("first day", result.ValueLabels[DateOnly.MinValue]);
    }

    [Fact]
    public void CalendarPeriodsMatchMidnightUtcIncludingGapsAndPartialPeriods()
    {
        DateOnly[] dates = [new(2024, 2, 1), s_leapDay, s_leapDay, new(2024, 4, 3)];
        var utc = Array.ConvertAll(dates, date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)));
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(dates, "day"),
            ReadOnlySeries.Create(utc, "utc"),
            ReadOnlySeries.Create([1d, 2, 4, 8], "hours"),
        ];
        var months = frame.Resample<double>("day", "hours", ResamplingFrequency.Monthly, ResamplingMethod.Sum);
        Assert.Equal<DateOnly>([new(2024, 2, 1), new(2024, 4, 1)], months.Column<DateOnly>("period"));
        Assert.Equal<double>([7, 8], months.Column<double>("value"));

        var options = new ResamplingOptions { EmptyPeriodHandling = EmptyPeriodHandling.Zero, FirstMonthOfYear = 4, DataThrough = new(2024, 5, 2) };
        foreach (var frequency in Enum.GetValues<ResamplingFrequency>())
        {
            var expected = frame.Resample<double>("utc", "hours", frequency, ResamplingMethod.Sum, options);
            var actual = frame.Resample<double>("day", "hours", frequency, ResamplingMethod.Sum, options);
            Assert.Equal(expected.Column<DateTimeOffset>("period").Select(d => DateOnly.FromDateTime(d.UtcDateTime)),
                actual.Column<DateOnly>("period"));
            Assert.Equal<double>(expected.Column<double>("value"), actual.Column<double>("value"));
            Assert.Equal<bool>(expected.Column<bool>("complete"), actual.Column<bool>("complete"));
        }
    }
}
