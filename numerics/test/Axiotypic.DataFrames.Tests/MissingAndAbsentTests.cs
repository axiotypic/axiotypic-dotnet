// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class MissingAndAbsentTests
{
    private static readonly ColumnRef<int> s_id = Col.Named<int>("id");

    // Each type appears beside the answer that its definition gives, not one read from the library's type table.
    private static (Series Series, bool CanStore)[] EveryType()
    {
        var start = new DateTime(2024, 2, 29, 0, 0, 0, DateTimeKind.Utc);
        return
        [
            (One(1.0), true), (One(1f), true), (One((Half)1), true),
            (One(1L), false), (One(1UL), false), (One(1), false), (One(1U), false), (One((short)1), false),
            (One((ushort)1), false), (One((sbyte)1), false), (One((byte)1), false), (One((Int128)1), false),
            (One((UInt128)1), false), (One(new DateTime64(1)), false), (One(start), false),
            (One(new DateTimeOffset(start)), false), (One(new DateOnly(2024, 2, 29)), false), (One(true), false),
            (One('a'), false), (One("a"), false), (One(1m), false),
            (One<NaFloat<double>>(1.0), true), (One<NaFloat<float>>(1f), true), (One<NaFloat<Half>>((Half)1), true),
            (One<NaInt<long>>(1L), true), (One<NaInt<ulong>>(1UL), true), (One<NaInt<int>>(1), true),
            (One<NaInt<uint>>(1U), true), (One<NaInt<short>>((short)1), true), (One<NaInt<ushort>>((ushort)1), true),
            (One<NaInt<sbyte>>((sbyte)1), true), (One<NaInt<byte>>((byte)1), true), (One<NaInt<Int128>>((Int128)1), true),
            (One<NaInt<UInt128>>((UInt128)1), true), (One<NaInt<DateTime64>>(new DateTime64(1)), true),
            (One<NaValue<DateTime>>(start), true), (One<NaValue<DateTimeOffset>>(new DateTimeOffset(start)), true),
            (One<NaValue<DateOnly>>(new DateOnly(2024, 2, 29)), true), (One<NaValue<bool>>(true), true),
            (One<NaValue<char>>('a'), true), (One<NaValue<string>>("a"), true), (One<NaValue<decimal>>(1m), true),
        ];

        static Series One<T>(T value) where T : IEquatable<T> => Series.Create([value], "value");
    }

    [Fact]
    public void ATypeCanStoreMissingExactlyWhenAJoinCanLeaveAGapInIt()
    {
        var types = EveryType();
        Assert.Equal(Enum.GetValues<SeriesDataType>().Order(), types.Select(type => type.Series.DataType).Order());
        ReadOnlyDataFrame left = [ReadOnlySeries.Create([1, 2], "id")];
        foreach (var (series, expected) in types)
        {
            Assert.True(expected == series.CanStoreMissing(), $"{series.DataType}");
            Assert.Equal(expected, series.AsReadOnly().CanStoreMissing());

            var right = DataFrame.Create(Series.Create([1], "id"), series);
            var error = Record.Exception(() => Join(right));
            Assert.Equal(expected, error is null);
            Assert.True(error is null or ArgumentException { ParamName: "right" }, $"{series.DataType}: {error}");

            // AllowMissing changes only the types that need it, and a join always accepts its result.
            var allowed = right.WithColumn(Series.CreateColumnReference("value", series.DataType).AllowMissing());
            Assert.True(allowed[1].CanStoreMissing());
            Assert.Equal(expected, allowed[1].DataType == series.DataType);
            Assert.Equal(1, Join(allowed).Profile()[1].MissingCount);
        }

        ReadOnlyDataFrame Join(IReadOnlyDataFrame right) =>
            left.Join(right, s_id, s_id, JoinKind.Left, JoinRelationship.OneToOne, 2);
    }

    [Fact]
    public void TheCheckDependsOnTheTypeAndNotOnTheValuesOrIsNullable()
    {
        Assert.True(Series.Create(Array.Empty<double>()).CanStoreMissing());
        Assert.True(Series.Create([0.0, double.PositiveInfinity]).CanStoreMissing());
        Assert.False(Series.Create([double.NaN]).IsNullable);

        // Null text is a missing observation, but a join does not use null to fill a gap.
        var text = Series.Create<string>(["a", null!], "text");
        Assert.Equal(1, DataFrame.Create(text).Profile()[0].MissingCount);
        Assert.False(text.CanStoreMissing());

        Assert.Throws<ArgumentNullException>("series", () => ((IReadOnlySeries)null!).CanStoreMissing());
    }

    [Fact]
    public void IsMissingSelectsTheRowsThatTheProfileCountsAndIsPresentSelectsTheRest()
    {
        Check([0, int.MaxValue, int.MinValue], []);
        Check([0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, -double.NaN], [1, 4]);
        Check([0f, float.NaN, float.PositiveInfinity], [1]);
        Check([(Half)0, Half.NaN, Half.NegativeInfinity], [1]);
        Check<NaFloat<double>>([NaFloat<double>.Na, 0.0, double.PositiveInfinity], [0]);
        Check<NaInt<int>>([0, NaInt<int>.Na, int.MinValue], [1]);
        Check<NaValue<string>>(["", NaValue<string>.Na, "NA"], [1]);
        Check<NaValue<bool>>([false, NaValue<bool>.Na], [1]);
        Check<string>(["", null!, "NaN"], [1]);
        Check([double.NaN, double.NaN], [0, 1]);
        Check<double>([], []);

        static void Check<T>(T[] values, int[] expected) where T : IEquatable<T>
        {
            var column = Col.Named<T>("value");
            foreach (IReadOnlyDataFrame frame in new IReadOnlyDataFrame[]
            {
                DataFrame.Create(Series.Create(values, "value")),
                ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "value")),
            })
            {
                var missing = frame.SelectRows(column.IsMissing());
                Assert.Equal(expected, missing.Indices);
                Assert.Equal(frame.Profile()[0].MissingCount, missing.Count);
                Assert.Equal(Enumerable.Range(0, values.Length).Except(expected), frame.SelectRows(column.IsPresent()).Indices);
                Assert.Equal(expected, frame.SelectRows(column.IsPresent().Not()).Indices);
            }
        }
    }

    [Fact]
    public void AnOptionalColumnIsFalseOnlyWhenNoColumnHasTheName()
    {
        var hours = Col.Named<double>("hours");
        Series[] columns =
        [
            Series.Create([double.NaN, double.NaN], "hours"),
            Series.Create(["A", "B"], "site"),
            Series.Create([1, 2], "twice"),
            Series.Create([1.0, 2.0], "twice"),
            Series.Create([1, 2]),
        ];
        foreach (IReadOnlyDataFrame frame in new IReadOnlyDataFrame[]
        {
            DataFrame.Create(columns),
            DataFrame.Create(columns).AsReadOnly(),
            new CustomFrame(columns),
        })
        {
            // Every value is missing, but the column is there.
            Assert.True(frame.TryGetColumn(hours, out var byReference));
            Assert.Same(frame[0], byReference);
            Assert.True(frame.TryGetColumn<double>("hours", out var byName));
            Assert.Same(frame[0], byName);

            Assert.False(frame.TryGetColumn(Col.Named<double>("Hours"), out byReference));
            Assert.Null(byReference);
            Assert.False(frame.TryGetColumn<double>("weight", out byName));
            Assert.Null(byName);

            Same(name: "site", "Expected");
            Same(name: "twice", "Columns 2 and 3");
            Assert.Throws<ArgumentNullException>("name", () => frame.TryGetColumn<double>((string)null!, out _));
            Assert.Throws<ArgumentException>("name", () => frame.TryGetColumn<double>(" ", out _));
            Assert.Throws<ArgumentException>(() => frame.TryGetColumn<Guid>("weight", out _));
            Assert.Throws<ArgumentNullException>("reference", () => frame.TryGetColumn((ColumnRef<double>)null!, out _));

            // The optional lookup reports an error in a column that exists just as the required one does.
            void Same(string name, string text)
            {
                var required = Assert.Throws<ArgumentException>("frame", () => frame.Column<double>(name));
                var optional = Assert.Throws<ArgumentException>("frame", () => frame.TryGetColumn<double>(name, out _));
                Assert.Contains(text, optional.Message, StringComparison.Ordinal);
                Assert.Equal(required.Message, optional.Message);
                optional = Assert.Throws<ArgumentException>("frame", () => frame.TryGetColumn(Col.Named<double>(name), out _));
                Assert.Equal(required.Message, optional.Message);
            }
        }

        Assert.Throws<ArgumentNullException>("frame", () => ((DataFrame)null!).TryGetColumn(hours, out _));
        Assert.Throws<ArgumentNullException>("frame", () => ((DataFrame)null!).TryGetColumn<double>("hours", out _));
        Assert.False(DataFrame.Create().TryGetColumn(hours, out _));
    }

    [Fact]
    public void UnequalLengthsThrowEvenWhenTheOptionalColumnIsAbsent()
    {
        var columns = new ListCollection<Series>();
        columns.Add(Series.Create([1, 2], "id"));
        columns.Add(Series.Create([1.0, 2.0], "hours"));
        var shared = new DataFrame(columns, "visits");
        Assert.False(shared.TryGetColumn<double>("weight", out _));
        columns[1] = Series.Create([1.0], "hours");
        foreach (IReadOnlyDataFrame frame in new IReadOnlyDataFrame[] { shared, new CustomFrame([.. columns]) })
        {
            foreach (var name in new[] { "weight", "hours", "id" })
            {
                Assert.Throws<ArgumentException>("frame", () => frame.TryGetColumn<double>(name, out _));
            }
        }
    }

    [Fact]
    public void AnOptionalLookupAllocatesNothingWhetherOrNotTheColumnIsThere()
    {
        var hours = Col.Named<double>("hours");
        var weight = Col.Named<double>("weight");
        var mutable = DataFrame.Create(Series.Create([1.0], "hours"));
        var frozen = mutable.AsReadOnly();
        _ = Found();

        var before = AllocationCounter.Start();
        var found = Found();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(2, found);

        int Found() => (mutable.TryGetColumn(hours, out _) ? 1 : 0) + (frozen.TryGetColumn(hours, out _) ? 1 : 0)
            + (mutable.TryGetColumn(weight, out _) ? 1 : 0) + (frozen.TryGetColumn(weight, out _) ? 1 : 0);
    }

    // Implements only the members that the interface had before the optional lookup.
    private sealed class CustomFrame(params IReadOnlySeries[] columns) : IReadOnlyDataFrame
    {
        public string? Name => null;
        public int Count => columns.Length;
        public IReadOnlySeries this[int index] => columns[index];
        public IReadOnlySeries? this[string name] => throw new NotSupportedException();
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => columns;
    }
}
