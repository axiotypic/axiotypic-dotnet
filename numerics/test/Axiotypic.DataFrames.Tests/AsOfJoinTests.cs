// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class AsOfJoinTests
{
    private static readonly DateTimeOffset s_start = new(2024, 2, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly ColumnRef<string> s_participant = Col.Named<string>("participant");
    private static readonly ColumnRef<DateTimeOffset> s_visited = Col.Named<DateTimeOffset>("visited");
    private static readonly ColumnRef<NaValue<DateTimeOffset>> s_measured = Col.Named<NaValue<DateTimeOffset>>("measured");
    private static readonly ColumnRef<double> s_reading = Col.Named<double>("reading");

    private static ReadOnlyDataFrame Visits(params (string Participant, double Minute)[] rows) =>
    [
        ReadOnlySeries.Create([.. rows.Select(row => row.Participant)], "participant"),
        ReadOnlySeries.Create([.. rows.Select(row => s_start.AddMinutes(row.Minute))], "visited"),
    ];

    private static ReadOnlyDataFrame Readings(params (string Participant, double Minute)[] rows) =>
    [
        ReadOnlySeries.Create([.. rows.Select(row => row.Participant)], "participant"),
        ReadOnlySeries.Create<NaValue<DateTimeOffset>>(
            [.. rows.Select(row => double.IsNaN(row.Minute) ? NaValue<DateTimeOffset>.Na : s_start.AddMinutes(row.Minute))], "measured"),
        ReadOnlySeries.Create([.. rows.Select((_, i) => 100.0 + i)], "reading"),
    ];

    private static ReadOnlyDataFrame Visits() =>
        Visits(("A", 4), ("B", 5), ("A", 6), ("A", 9), ("A", 10), ("C", 6), ("A", 13));

    private static ReadOnlyDataFrame Readings() => Readings(("A", 1), ("B", 4), ("A", 6), ("A", 6), ("A", 12));

    private static FrameJoin Join(ReadOnlyDataFrame visits, ReadOnlyDataFrame readings, TimeSpan maxAge,
        ExactTimeHandling exactTimes = ExactTimeHandling.Include) =>
        visits.JoinAsOf(readings, (s_visited, s_measured), [(s_participant, s_participant)], exactTimes, maxAge, visits.RowCount);

    [Fact]
    public void EachVisitGetsItsOwnParticipantsLatestReadingWithinTheAgeLimit()
    {
        var joined = Join(Visits(), Readings(), TimeSpan.FromMinutes(3));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6], joined.LeftRows);
        Assert.Equal([0, 1, 3, 3, -1, -1, 4], joined.RightRows);
        Assert.Equal(["participant", "visited", "measured", "reading"], joined.Frame.Select(column => column.Name));
        Assert.Equal([100, 101, 103, 103, double.NaN, double.NaN, 104], joined.Frame.Column(s_reading).ToArray());
        Assert.Equal(s_start.AddMinutes(1), joined.Frame.Column(s_measured)[0].Value);
        Assert.False(joined.Frame.Column(s_measured)[4].HasValue);
        Assert.Equal(["A", "B", "A", "A", "A", "C", "A"], joined.Frame.Column(s_participant).ToArray());
    }

    [Fact]
    public void AReadingTimeWithoutGapsWorksAfterAllowMissing()
    {
        var measured = Col.Named<DateTimeOffset>("measured");
        ReadOnlyDataFrame readings =
        [
            ReadOnlySeries.Create(["A", "B", "A", "A"], "participant"),
            ReadOnlySeries.Create([s_start.AddMinutes(1), s_start.AddMinutes(4), s_start.AddMinutes(6), s_start.AddMinutes(6)], "measured"),
            ReadOnlySeries.Create([98.0, 85, 97, 96], "reading"),
        ];
        var latest = Join(Visits(("A", 4), ("B", 5), ("A", 6), ("C", 6)), readings.WithColumn(measured.AllowMissing()), TimeSpan.FromMinutes(3));
        Assert.Equal([98, 85, 96, double.NaN], latest.Frame.Column(s_reading).ToArray());
        Assert.Equal([0, 1, 3, -1], latest.RightRows);
        Assert.Equal([2, 3], readings.GroupByColumns(s_participant, measured).DuplicateRows().Indices);
    }

    [Fact]
    public void ExcludingTheSameInstantLooksFurtherBack()
    {
        Assert.Equal([0, 1, -1, 3, -1, -1, 4], Join(Visits(), Readings(), TimeSpan.FromMinutes(3), ExactTimeHandling.Exclude).RightRows);
        Assert.Equal([0, 1, 0, 3, 3, -1, 4], Join(Visits(), Readings(), TimeSpan.MaxValue, ExactTimeHandling.Exclude).RightRows);
        Assert.Equal([0, 1, 3, 3, 3, -1, 4], Join(Visits(), Readings(), TimeSpan.MaxValue).RightRows);
    }

    [Fact]
    public void AnAgeOfZeroNeedsTheSameInstantAndOneTickTooManyIsTooOld()
    {
        Assert.Equal([-1, -1, 3, -1, -1, -1, -1], Join(Visits(), Readings(), TimeSpan.Zero).RightRows);
        var visit = Visits(("A", 3));
        var reading = Readings(("A", 0));
        Assert.Equal([0], Join(visit, reading, TimeSpan.FromMinutes(3)).RightRows);
        Assert.Equal([-1], Join(visit, reading, TimeSpan.FromMinutes(3) - TimeSpan.FromTicks(1)).RightRows);
        Assert.Throws<ArgumentOutOfRangeException>("maxAge", () => Join(visit, reading, TimeSpan.FromTicks(-1)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void TimesCompareAsInstantsWhateverTheirOffsets(bool leftCanBeMissing, bool rightCanBeMissing)
    {
        // The wall clock shows a later time than the visit, but the first two instants are not later.
        var (left, visited) = Times(leftCanBeMissing, "visited", s_start.ToOffset(TimeSpan.FromHours(-5)));
        var (right, time) = Times(rightCanBeMissing, "time",
            s_start.AddTicks(-1).ToOffset(TimeSpan.FromHours(9)), s_start.ToOffset(TimeSpan.FromHours(2)), s_start.AddTicks(1));
        Assert.Equal([1], left.JoinAsOf(right, (visited, time), [], ExactTimeHandling.Include, TimeSpan.Zero, 1).RightRows);
        var before = left.JoinAsOf(right, (visited, time), [], ExactTimeHandling.Exclude, TimeSpan.MaxValue, 1);
        Assert.Equal([0], before.RightRows);
        var kept = rightCanBeMissing
            ? before.Frame.Column<NaValue<DateTimeOffset>>("time")[0].Value
            : before.Frame.Column<DateTimeOffset>("time")[0];
        Assert.Equal(TimeSpan.FromHours(9), kept.Offset);

        static (ReadOnlyDataFrame Frame, ColumnRef Time) Times(bool canBeMissing, string name, params DateTimeOffset[] values)
        {
            var plain = Col.Named<DateTimeOffset>(name);
            var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, name));
            return canBeMissing ? (frame.WithColumn(plain.AllowMissing()), Col.Named<NaValue<DateTimeOffset>>(name)) : (frame, plain);
        }
    }

    [Fact]
    public void TheWholeRangeOfTimesFitsWithoutAnAgeLimit()
    {
        var left = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([DateTimeOffset.MinValue, DateTimeOffset.MaxValue], "visited"));
        var right = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([DateTimeOffset.MinValue], "time"));
        var times = ((ColumnRef)s_visited, (ColumnRef)Col.Named<DateTimeOffset>("time"));
        Assert.Equal([0, 0], left.JoinAsOf(right, times, [], ExactTimeHandling.Include, TimeSpan.MaxValue, 2).RightRows);
        var nullable = right.WithColumn(Col.Named<DateTimeOffset>("time").AllowMissing());
        times.Item2 = Col.Named<NaValue<DateTimeOffset>>("time");
        Assert.Equal([-1, 0], left.JoinAsOf(nullable, times, [], ExactTimeHandling.Exclude, TimeSpan.MaxValue, 2).RightRows);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MatchesAgreeWithTryingEveryReading(bool grouped)
    {
        var random = new Pcg64Dxsm(1658);
        int matched = 0;
        for (int trial = 0; trial < 300; trial++)
        {
            var (left, leftTimes, leftGroups) = Side(random.NextInt32(12), "visited", "visit");
            var (right, rightTimes, rightGroups) = Side(random.NextInt32(12), "measured", "row");
            var exact = random.NextInt32(2) == 0 ? ExactTimeHandling.Include : ExactTimeHandling.Exclude;
            var maxAge = random.NextInt32(4) == 0 ? TimeSpan.MaxValue : TimeSpan.FromMinutes(random.NextInt32(5));
            (ColumnRef, ColumnRef)[] keys = grouped ? [(s_participant, s_participant), (Col.Named<int>("site"), Col.Named<int>("site"))] : [];
            if (!grouped)
            {
                right = right.DropColumns(s_participant, Col.Named<int>("site"));
            }

            var joined = left.JoinAsOf(right, (Col.Named<NaValue<DateTimeOffset>>("visited"), s_measured), keys, exact, maxAge, 12);
            var expected = new int[leftTimes.Length];
            for (int i = 0; i < expected.Length; i++)
            {
                expected[i] = -1;
                for (int j = 0; j < rightTimes.Length; j++)
                {
                    // A comparison with a missing time is false.
                    bool eligible = exact == ExactTimeHandling.Include ? rightTimes[j] <= leftTimes[i] : rightTimes[j] < leftTimes[i];
                    if (eligible && leftTimes[i] - rightTimes[j] <= maxAge && (!grouped || (leftGroups[i] is not null && leftGroups[i] == rightGroups[j]))
                        && (expected[i] < 0 || rightTimes[j] >= rightTimes[expected[i]]))
                    {
                        expected[i] = j;
                    }
                }
            }

            Assert.Equal(expected, joined.RightRows);
            Assert.Equal(Enumerable.Range(0, expected.Length), joined.LeftRows);
            Assert.Equal(expected.Select(j => j < 0 ? double.NaN : j), joined.Frame.Column<double>("row"));
            Assert.Equal(Enumerable.Range(0, expected.Length).Select(i => (double)i), joined.Frame.Column<double>("visit"));
            matched += expected.Count(j => j >= 0);
        }

        Assert.InRange(matched, 200, 1500);

        // Times rise within each group while the groups alternate. A few times and keys are missing.
        (ReadOnlyDataFrame Frame, DateTimeOffset?[] Times, (string, int)?[] Groups) Side(int count, string time, string number)
        {
            var clocks = new int[4];
            var names = new string[count];
            var sites = new int[count];
            var times = new DateTimeOffset?[count];
            for (int i = 0; i < count; i++)
            {
                int person = grouped ? random.NextInt32(2) : 0;
                int site = grouped ? random.NextInt32(2) : 0;
                clocks[(2 * person) + site] += random.NextInt32(3);
                names[i] = random.NextInt32(8) == 0 ? null! : person == 0 ? "A" : "B";
                sites[i] = site;
                times[i] = random.NextInt32(8) == 0 ? null : s_start.AddMinutes(clocks[(2 * person) + site]);
            }

            return (
            [
                ReadOnlySeries.Create(names, "participant"),
                ReadOnlySeries.Create(sites, "site"),
                ReadOnlySeries.Create([.. times.Select(value => value is { } t ? (NaValue<DateTimeOffset>)t : default)], time),
                ReadOnlySeries.Create([.. Enumerable.Range(0, count).Select(i => (double)i)], number),
            ], times, [.. names.Select((name, i) => name is null ? ((string, int)?)null : (name, sites[i]))]);
        }
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(2, 0)]
    public void EmptyInputsKeepTheirColumns(int visits, int readings)
    {
        var joined = Join(Visits([.. Visits(("A", 4), ("A", 5)).Column(s_participant).Take(visits).Select(name => (name, 4.0))]),
            Readings([.. Enumerable.Range(0, readings).Select(i => ("A", (double)i))]), TimeSpan.MaxValue);
        Assert.Equal(visits, joined.Frame.RowCount);
        Assert.Equal(4, joined.Frame.Count);
        Assert.Equal(Enumerable.Repeat(-1, visits), joined.RightRows);
    }

    [Fact]
    public void TimesThatGoBackAreReportedWithBothRows()
    {
        // The row of B between them is in order, and so is each group on its own up to the inversion.
        var error = Assert.Throws<ArgumentException>("left",
            () => Join(Visits(("A", 4), ("B", 1), ("A", 3)), Readings(), TimeSpan.MaxValue));
        Assert.Contains("left times go back from row 0 to row 2", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("right",
            () => Join(Visits(), Readings(("A", 5), ("C", 9), ("A", double.NaN), ("A", 4)), TimeSpan.MaxValue));
        Assert.Contains("right times go back from row 0 to row 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachTimeIsCheckedAgainstTheOneBeforeIt()
    {
        // The last time is later than the first of its group, but earlier than the second.
        var error = Assert.Throws<ArgumentException>("left",
            () => Join(Visits(("A", 1), ("A", 5), ("A", 3)), Readings(), TimeSpan.MaxValue));
        Assert.Contains("left times go back from row 1 to row 2", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("right",
            () => Join(Visits(), Readings(("A", 1), ("A", 5), ("A", 3)), TimeSpan.MaxValue));
        Assert.Contains("right times go back from row 1 to row 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowWithAMissingKeyHasNoPlaceInTheOrder() =>
        Assert.Equal([-1, 1], Join(Visits((null!, 9), ("A", 4)), Readings((null!, 8), ("A", 4), (null!, 1)), TimeSpan.MaxValue).RightRows);

    [Fact]
    public void AMatchedGapDiffersFromAnAbsentReading()
    {
        var readings = Readings(("A", 1), ("A", 2)).WithColumn(ReadOnlySeries.Create([7.0, double.NaN], "reading"));
        var joined = Join(Visits(("A", 3), ("B", 3)), readings, TimeSpan.MaxValue);
        Assert.Equal([double.NaN, double.NaN], joined.Frame.Column(s_reading).ToArray());
        Assert.Equal([1, -1], joined.RightRows);
        Assert.True(joined.Frame.Column(s_measured)[0].HasValue);
        Assert.False(joined.Frame.Column(s_measured)[1].HasValue);
    }

    [Fact]
    public void KeysMatchByTheirComparerAndKeepTheLeftSpelling()
    {
        static ReadOnlyDataFrame Spell(ReadOnlyDataFrame frame, params string[] names) => frame.WithColumn(
            ReadOnlySeries.Create(names, "participant", ReadOnlyCategorySet.Create(
                new HashSet<string>(["Ann", "Bo"], StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase)));

        var joined = Join(Spell(Visits(("", 4), ("", 5)), "ANN", "bo"), Spell(Readings(("", 1), ("", 2)), "ann", "Ann"), TimeSpan.MaxValue);
        Assert.Equal([1, -1], joined.RightRows);
        Assert.Equal(["ANN", "bo"], joined.Frame.Column(s_participant).ToArray());
    }

    [Fact]
    public void OverlappingNamesAndColumnsWithoutAGapAreRejected()
    {
        // This column can store a gap, so only its name is wrong.
        var overlapping = Readings().WithColumn(ReadOnlySeries.Create(new double[5], "visited"));
        var overlap = Assert.Throws<ArgumentException>("right", () => Join(Visits(), overlapping, TimeSpan.MaxValue));
        Assert.Contains("overlapping column 'visited'", overlap.Message, StringComparison.Ordinal);
        var whole = Readings().WithColumn(ReadOnlySeries.Create([1, 2, 3, 4, 5], "count"));
        var error = Assert.Throws<ArgumentException>("right", () => Join(Visits(), whole, TimeSpan.MaxValue));
        Assert.Contains("'count'", error.Message, StringComparison.Ordinal);
        Assert.Contains("AllowMissing", error.Message, StringComparison.Ordinal);
        // Every one of these visits has a reading, so no gap is needed.
        Assert.Equal([1], Join(Visits(("A", 1)), whole, TimeSpan.MaxValue).Frame.Column<int>("count").ToArray());
    }

    [Fact]
    public void APlainReadingTimeNeedsAllowMissingOnlyWhenAVisitHasNoMatch()
    {
        var time = Col.Named<DateTimeOffset>("time");
        ReadOnlyDataFrame readings = [ReadOnlySeries.Create([s_start], "time")];
        Assert.Equal([s_start], Match(3).Frame.Column(time).ToArray());
        var error = Assert.Throws<ArgumentException>("right", () => Match(-3));
        Assert.Contains("'time'", error.Message, StringComparison.Ordinal);

        FrameJoin Match(double minute) => Visits(("A", minute)).JoinAsOf(readings, (s_visited, time), [], ExactTimeHandling.Include, TimeSpan.MaxValue, 1);
    }

    [Fact]
    public void ARowLimitBelowTheNumberOfVisitsStopsBeforeMatching()
    {
        var keys = new[] { ((ColumnRef)s_participant, (ColumnRef)s_participant) };
        var error = Assert.Throws<InvalidOperationException>(() =>
            Visits().JoinAsOf(Readings(), (s_visited, s_measured), keys, ExactTimeHandling.Include, TimeSpan.MaxValue, maxRows: 6));
        Assert.Contains("6 rows at left row 6", error.Message, StringComparison.Ordinal);
        Assert.Equal(7, Visits().JoinAsOf(Readings(), (s_visited, s_measured), keys, ExactTimeHandling.Include, TimeSpan.MaxValue, 7).Frame.RowCount);
        Assert.Throws<ArgumentOutOfRangeException>("maxRows", () =>
            Visits().JoinAsOf(Readings(), (s_visited, s_measured), keys, ExactTimeHandling.Include, TimeSpan.MaxValue, -1));
    }

    [Fact]
    public void InvalidArgumentsAreNamed()
    {
        Assert.Throws<ArgumentOutOfRangeException>("exactTimes", () => Join(Visits(), Readings(), TimeSpan.Zero, (ExactTimeHandling)2));
        Check("times", (s_participant, s_measured), []);
        Check("times", (s_visited, s_reading), []);
        Check("left", (Col.Named<DateTimeOffset>("unknown"), s_measured), []);
        Check("right", (s_visited, Col.Named<DateTimeOffset>("measured")), []);
        var other = Visits(("A", 1)).RenameColumn(s_participant, "person");
        Assert.Throws<ArgumentException>("keys", () =>
            other.JoinAsOf(other, (s_visited, s_visited), [(s_visited, s_visited)], ExactTimeHandling.Include, TimeSpan.Zero, 1));
        Assert.Throws<ArgumentNullException>("times", () => Visits().JoinAsOf(Readings(), (null!, s_measured), [], ExactTimeHandling.Include, TimeSpan.Zero, 7));
        Assert.Throws<ArgumentNullException>("keys", () => Visits().JoinAsOf(Readings(), (s_visited, s_measured), null!, ExactTimeHandling.Include, TimeSpan.Zero, 7));

        static void Check(string parameter, (ColumnRef, ColumnRef) times, (ColumnRef, ColumnRef)[] keys) =>
            Assert.Throws<ArgumentException>(parameter, () => Visits().JoinAsOf(Readings(), times, keys, ExactTimeHandling.Include, TimeSpan.Zero, 7));
    }

    [Fact]
    public void ATimeColumnCannotAlsoBeAKeyOnEitherSide()
    {
        var booked = Col.Named<DateTimeOffset>("booked");
        var measured = Col.Named<DateTimeOffset>("measured");
        var stored = Col.Named<DateTimeOffset>("stored");
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create([s_start], "visited"), ReadOnlySeries.Create([s_start], "booked")];
        ReadOnlyDataFrame readings = [ReadOnlySeries.Create([s_start], "measured"), ReadOnlySeries.Create([s_start], "stored")];
        Assert.Equal([0], Match(booked, stored).RightRows);
        Assert.Throws<ArgumentException>("keys", () => Match(s_visited, stored));
        Assert.Throws<ArgumentException>("keys", () => Match(booked, measured));

        FrameJoin Match(ColumnRef left, ColumnRef right) =>
            visits.JoinAsOf(readings, (s_visited, measured), [(left, right)], ExactTimeHandling.Include, TimeSpan.Zero, 1);
    }

    [Fact]
    public void TheResultHasTheNameOfTheLeftFrame()
    {
        var visits = new ReadOnlyDataFrame([.. Visits()], "visits");
        Assert.Equal("visits", Join(visits, new ReadOnlyDataFrame([.. Readings()], "readings"), TimeSpan.MaxValue).Frame.Name);
        Assert.Null(Join(Visits(), new ReadOnlyDataFrame([.. Readings()], "readings"), TimeSpan.MaxValue).Frame.Name);
    }

    [Fact]
    public void TheResultDoesNotFollowLaterEdits()
    {
        var hours = Series.Create([1.0, 2], "hours");
        var amount = Series.Create([5.0], "amount");
        amount.ValueLabels.Add(5, "high");
        var left = DataFrame.Create(Series.Create([s_start, s_start], "visited"), hours);
        var right = DataFrame.Create(Series.Create([s_start], "time"), amount);
        var joined = left.JoinAsOf(right, (s_visited, Col.Named<DateTimeOffset>("time")), [], ExactTimeHandling.Include, TimeSpan.Zero, 2);
        hours[0] = 9;
        amount[0] = 9;
        amount.ValueLabels.Clear();
        Assert.Equal([1.0, 2], joined.Frame.Column<double>("hours").ToArray());
        Assert.Equal([5.0, 5], joined.Frame.Column<double>("amount").ToArray());
        Assert.Equal("high", Assert.IsType<ReadOnlySeries<double>>(joined.Frame["amount"]).ValueLabels[5]);
    }
}
