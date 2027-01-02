// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FrameOperationsTests
{
    [Fact]
    public void ProjectionAndDropKeepTheChosenOrderAndRenameOnlyTheResult()
    {
        var site = Col.Named<string>("site");
        var hours = Col.Named<double>("hours");
        var visits = new ReadOnlyDataFrame([
            ReadOnlySeries.Create([3.0, 1.0], "hours"),
            ReadOnlySeries.Create([1, 2], "id"),
            ReadOnlySeries.Create(["A", "B"], "site"),
        ], "visits");

        var chosen = visits.SelectColumns(site, hours);
        Assert.Equal("visits", chosen.Name);
        Assert.Same(visits[2], chosen[0]);
        Assert.Same(visits[0], chosen[1]);
        var remaining = visits.DropColumns(hours);
        Assert.Same(visits[1], remaining[0]);
        Assert.Same(visits[2], remaining[1]);

        var renamed = chosen.RenameColumn(hours, "Hours");
        Assert.Same(visits[2], renamed[0]);
        Assert.Equal("hours", chosen[1].Name);
        Assert.Equal("Hours", renamed[1].Name);
        Assert.Equal(3, renamed.Column<double>("Hours")[0]);
        Assert.Throws<ArgumentException>(() => chosen.RenameColumn(hours, "site"));
        Assert.Throws<ArgumentException>(() => chosen.RenameColumn(0, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => chosen.RenameColumn(2, "other"));
        Assert.Throws<ArgumentException>(() => visits.SelectColumns(hours, hours));
        Assert.Throws<ArgumentException>(() => visits.DropColumns(site, site));
        Assert.Throws<ArgumentException>(() => visits.DropColumns(Col.Named<double>("Hours")));
        Assert.Throws<ArgumentException>(() => visits.SelectColumns(Col.Named<int>("hours")));
    }

    [Fact]
    public void PositionsCanRepairAmbiguousAndUnnamedColumns()
    {
        ReadOnlyDataFrame input = [ReadOnlySeries.Create([1], "x"), ReadOnlySeries.Create([2]), ReadOnlySeries.Create([3.0], "x")];
        var x = Col.Named<int>("x");
        var error = Assert.Throws<ArgumentException>(() => input.SelectColumns(x));
        Assert.Contains("0 and 2", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => input.WithColumn(Series.Create([4], "x")));
        Assert.Throws<ArgumentException>(() => input.DropColumns());
        Assert.Throws<ArgumentException>(() => input.RenameColumn(x, "z"));
        var output = input.RenameColumn(2, "X").RenameColumn(1, "y");
        Assert.Equal(1, output.Column(x)[0]);
        Assert.Equal(2, output.Column<int>("y")[0]);
        Assert.Equal(3, output.Column<double>("X")[0]);
        Assert.Null(input[1].Name);
        Assert.Equal("x", input[2].Name);
        Assert.Null(input.Snapshot()[1].Name);
        ReadOnlyDataFrame triple = [input[0], input[2], input[0]];
        Assert.Throws<ArgumentException>(() => triple.RenameColumn(1, "y"));
        Assert.Throws<ArgumentException>(() => input.RenameColumn(1, "y"));
    }

    [Fact]
    public void OnlyAFrameWithoutRowsCanLoseItsLastColumn()
    {
        var id = Col.Named<int>("id");
        var empty = ReadOnlyDataFrame.Empty.WithColumn(Series.Create(Array.Empty<int>(), "id"));
        Assert.Empty(empty.DropColumns(id));
        Assert.Empty(empty.SelectColumns());
        Assert.Empty(ReadOnlyDataFrame.Empty.TakeRows(Array.Empty<int>()));
        var values = Series.Create([7], "id");
        Assert.Throws<ArgumentException>(() => empty.WithColumn(values));
        var frame = ReadOnlyDataFrame.Empty.WithColumn(values);
        Assert.Equal(7, frame.Column(id)[0]);
        Assert.Throws<ArgumentException>(() => frame.DropColumns(id));
        Assert.Throws<ArgumentException>(() => frame.SelectColumns());
        Assert.Throws<ArgumentException>("column", () => frame.WithColumn(Series.Create([2])));
        Assert.Throws<ArgumentException>("column", () => frame.WithColumn(Series.Create([2], " ")));
        Assert.Throws<ArgumentException>(() => frame.WithColumn(Series.Create([1, 2], "id")));
    }

    [Fact]
    public void ExpressionsReadTheInputOnceAndCanChangeTheTypeInPlace()
    {
        var site = Col.Named<string>("site");
        var times = Series.Create([1, 2], "hours");
        var sites = Series.Create(["a", "b"], "site", categories: ["a", "b"]);
        sites.ValueLabels.Add("a", "First");
        DataFrame input = [sites, times];
        var calls = 0;
        var result = input.WithColumn(site.Map(value =>
        {
            calls++;
            return value.ToUpperInvariant();
        })).WithColumn(site.Map("first", value => value == "A"))
            .WithColumn(site.Map("site", value => value[0]));

        Assert.Equal(2, calls);
        Assert.Equal(['A', 'B'], result.Column<char>("site").ToArray());
        Assert.Equal("hours", result[1].Name);
        Assert.Equal([true, false], result.Column<bool>("first").ToArray());
        Assert.False(result[0].IsCategorical);
        Assert.False(result[0].HasValueLabels);
        Assert.Equal("a", input.Column(site)[0]);
        var cost = ReadOnlySeries.Create([3m, 4m], "hours");
        var replaced = result.WithColumn(cost);
        Assert.Same(cost, replaced[1]);
        Assert.Same(result[2], replaced[2]);
        Assert.Throws<ArgumentException>(() => replaced.WithColumn(site.Map(value => value)));
        Assert.Throws<ArgumentException>(() => site.Map("bad", _ => Guid.Empty));
    }

    [Fact]
    public void ACollectionCastCannotExposeTheValidatedPositions()
    {
        var selection = RowSelection.Create(2, [0, 1]);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)selection.Indices)[0] = 1);
        Assert.Throws<NotSupportedException>(() => ((System.Collections.ICollection)selection.Indices).SyncRoot);
    }

    [Fact]
    public void SelectionsOwnTheirPositionsAndComposeInOriginalRowOrder()
    {
        int[] positions = [4, 0, 4];
        var a = RowSelection.Create(5, positions);
        positions[0] = 3;
        var b = RowSelection.Create(3, [2, 1]);
        var combined = a.Then(b);
        Assert.Equal(5, combined.InputLength);
        Assert.Equal(2, combined.Count);
        Assert.Equal([4, 0], combined.Indices.ToArray());

        double[] weights = [0.1, 0.2, 0.3, 0.4, 0.5];
        Assert.Equal([0.5, 0.1, 0.5], a.Apply(weights));
        Assert.Equal(b.Apply(a.Apply(weights)), combined.Apply<double>(weights.AsSpan()));
        ReadOnlyDataFrame input = [ReadOnlySeries.Create(weights, "weight"), ReadOnlySeries.Create(["a", "b", "c", "d", "e"], "id")];
        var taken = input.TakeRows(combined);
        Assert.Equal(["e", "a"], taken.Column<string>("id").ToArray());
        Assert.Equal([0.5, 0.1], taken.Column<double>("weight").ToArray());
        Assert.Equal([0.5, 0.1, 0.5], input.TakeRows(a).Column<double>("weight").ToArray());
        Assert.Empty(a.Then(RowSelection.FromMask([false, false, false])).Apply(weights));
        Assert.Throws<ArgumentException>(() => b.Then(a));
        Assert.Throws<ArgumentException>(() => b.Apply(weights));
        Assert.Throws<ArgumentException>(() => input.TakeRows(RowSelection.Create(0, [])));
        Assert.Throws<ArgumentOutOfRangeException>(() => RowSelection.Create(-1, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => RowSelection.Create(3, [1, -1]));
    }

    [Fact]
    public void ABooleanMaskFromNativeStorageKeepsEveryNonzeroEntry()
    {
        byte[] bytes = [0, 255, 1, 0, 2];
        var mask = new bool[bytes.Length];
        Buffer.BlockCopy(bytes, 0, mask, 0, bytes.Length);
        ReadOnlyDataFrame input = [ReadOnlySeries.Create([10, 20, 30, 40, 50], "id")];
        var kept = input.SelectRows(mask);
        Assert.Equal([1, 2, 4], kept.Indices.ToArray());
        Assert.Equal([20, 30, 50], input.FilterRows(mask).Column<int>("id").ToArray());
    }

    [Fact]
    public void BindingFailuresIdentifyTheFrameBeforeRunningUserCode()
    {
        var missing = Col.Named<int>("missing");
        ReadOnlyDataFrame input = [ReadOnlySeries.Create([1], "id")];
        Assert.Throws<ArgumentException>("frame", () => input.SelectColumns(missing));
        Assert.Throws<ArgumentException>("frame", () => input.DropColumns(missing));
        Assert.Throws<ArgumentException>("frame", () => input.RenameColumn(missing, "other"));
        Assert.Throws<ArgumentException>("frame", () => input.FilterRows(missing.Matches(_ => throw new InvalidOperationException())));
        Assert.Throws<ArgumentException>("frame", () => input.WithColumn(missing.Map(_ => throw new InvalidOperationException())));
        var duplicate = ReadOnlyDataFrame.Create(input[0], input[0]);
        Assert.Throws<ArgumentException>("frame", () => duplicate.WithColumn(Series.Create([2], "id")));
    }

    [Fact]
    public void MasksAndPositionsRespectLengthsAndInputOrder()
    {
        DataFrame input = [Series.Create([10, 20, 30], "id")];
        bool[] mask = [true, false, true];
        var kept = input.SelectRows(mask);
        mask[0] = false;
        Assert.Equal([0, 2], kept.Indices.ToArray());
        Assert.Equal([30], input.FilterRows(mask.AsSpan()).Column<int>("id").ToArray());
        Assert.Equal([30, 20, 10], input.TakeRows([2, 1, 0]).Column<int>("id").ToArray());
        Assert.Empty(input.SliceRows(3, 0).Column<int>("id"));
        Assert.Throws<ArgumentException>(() => input.SelectRows([true, true]));
        Assert.Throws<ArgumentException>(() => input.FilterRows([true, true, true, true]));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.TakeRows([2, 3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.SliceRows(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.SliceRows(1, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.SliceRows(0, -1));
    }

    [Fact]
    public void PredicatesDistinguishMissingValuesFromInfinitiesAndUnknownResults()
    {
        NaValue<decimal>[] fees = [0m, default, 12.50m];
        DataFrame input = [
            Series.Create([double.NegativeInfinity, double.NaN, double.PositiveInfinity], "x"),
            Series.Create(fees, "fee"),
            Series.Create(["a", "b", null!], "name"),
        ];
        var x = Col.Named<double>("x");
        var fee = Col.Named<NaValue<decimal>>("fee");
        Assert.Equal([0, 2], input.SelectRows(x.IsPresent()).Indices.ToArray());
        Assert.Equal([0, 2], input.SelectRows(fee.IsPresent()).Indices.ToArray());
        Assert.Equal([0, 1], input.SelectRows(Col.Named<string>("name").IsPresent()).Indices.ToArray());
        var calls = 0;
        var selected = input.FilterRows(x.Matches(value =>
        {
            calls++;
            return value > 0;
        }));
        Assert.Equal(3, calls);
        Assert.Equal(2, selected.Column(fee)[0].Value.Scale);
        Assert.Throws<ArgumentException>(() => input.FilterRows(Col.Named<float>("x").IsPresent()));

        static bool? Positive(double value) => double.IsNaN(value) ? null : value > 0;
        var error = Assert.Throws<InvalidOperationException>(() => input.FilterRows(x.MatchesNullable(Positive)));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Equal([1, 2], input.SelectRows(x.MatchesNullable(Positive, UnknownRowHandling.Keep)).Indices.ToArray());
        Assert.Equal([2], input.SelectRows(x.MatchesNullable(Positive, UnknownRowHandling.Discard)).Indices.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => x.MatchesNullable(Positive, (UnknownRowHandling)42));
    }

    [Fact]
    public void ViewsShareValuesAndCategoriesWhileCopiesKeepUnusedLevelsAndLabels()
    {
        var levels = new CategorySet<string>(["low", "medium", "high"], ordered: true);
        var source = Series.Create(["low", "medium", "low"], "stage", levels);
        source.ValueLabels.Add("low", "First");
        var frame = new DataFrame([source], "visits");
        var stage = Col.Named<string>("stage");
        var slice = frame.SliceRows(1, 2);
        var view = frame.SelectColumns(stage).RenameColumn(stage, "rank");
        var copy = frame.TakeRows([1, 2]);
        var snapshot = frame.Snapshot();
        var empty = frame.FilterRows([false, false, false]);
        var readOnly = frame.AsReadOnly().TakeRows([0]);

        source[1] = "low";
        source.Name = "changed";
        _ = levels.Add("later");
        source.ValueLabels.Add("medium", "Second");
        Assert.Equal("low", slice.Column(stage)[0]);
        Assert.Equal("low", view.Column<string>("rank")[1]);
        Assert.Contains("later", Assert.IsType<ReadOnlySeries<string>>(slice[0]).Categories);
        Assert.Equal("medium", copy.Column(stage)[0]);
        Assert.Equal("medium", snapshot.Column(stage)[1]);
        Assert.Empty(empty.Column(stage));
        foreach (var result in new[] { copy, snapshot, empty, readOnly })
        {
            Assert.Equal("visits", result.Name);
            var series = Assert.IsType<ReadOnlySeries<string>>(result[0]);
            Assert.True(series.IsOrdinal);
            Assert.Equal(["low", "medium", "high"], series.Categories.ToArray());
            Assert.Equal("First", series.ValueLabels["low"]);
            Assert.False(series.ValueLabels.ContainsValue("medium"));
        }
    }

    [Fact]
    public void CopiesRetainCustomEqualityAndEmptyDeclaredOrders()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "A", "B" };
        var sites = Series.Create(["a"], "site", new CategorySet<string>((ISet<string>)keys));
        var copied = DataFrame.Create(sites).Snapshot();
        keys.Clear();
        var column = Assert.IsType<ReadOnlySeries<string>>(copied[0]);
        Assert.True(column.Categories.Contains("a"));
        Assert.True(column.Categories.Contains("B"));

        var ordered = Series.Create(Array.Empty<int>(), "stage", new CategorySet<int>([], ordered: true));
        var empty = DataFrame.Create(ordered).TakeRows(Array.Empty<int>());
        Assert.True(Assert.IsType<ReadOnlySeries<int>>(empty[0]).Categories.IsOrdered);
    }

    [Fact]
    public void EverySupportedSeriesCopiesTypedValuesWithoutUsingTheJsonCodec()
    {
        var seen = new HashSet<SeriesDataType>();
        void Check<T>(T value) where T : IEquatable<T>
        {
            var source = ReadOnlySeries.Create<T>([default!, value], "x");
            var frame = ReadOnlyDataFrame.Create(source);
            var result = frame.TakeRows([1, 0, 1]);
            Assert.True(seen.Add(source.DataType));
            Assert.Equal([value, default!, value], result.Column<T>("x").ToArray());
            Assert.Equal(value, frame.Snapshot().Column<T>("x")[1]);
        }

        Check<double>((double)1);
        Check<float>((float)1);
        Check<Half>((Half)1);
        Check<long>((long)1);
        Check<ulong>((ulong)1);
        Check<int>((int)1);
        Check<uint>((uint)1);
        Check<short>((short)1);
        Check<ushort>((ushort)1);
        Check<sbyte>((sbyte)1);
        Check<byte>((byte)1);
        Check<DateTime64>(new DateTime64(1));
        Check<DateTime>(DateTime.UnixEpoch);
        Check<DateTimeOffset>(DateTimeOffset.UnixEpoch);
        Check<bool>(true);
        Check<char>('Z');
        Check<string>("site");
        Check<NaFloat<double>>((double)1);
        Check<NaFloat<float>>((float)1);
        Check<NaFloat<Half>>((Half)1);
        Check<NaInt<long>>((long)1);
        Check<NaInt<ulong>>((ulong)1);
        Check<NaInt<int>>((int)1);
        Check<NaInt<uint>>((uint)1);
        Check<NaInt<short>>((short)1);
        Check<NaInt<ushort>>((ushort)1);
        Check<NaInt<sbyte>>((sbyte)1);
        Check<NaInt<byte>>((byte)1);
        Check<NaInt<DateTime64>>(new DateTime64(1));
        Check<NaValue<DateTime>>(DateTime.UnixEpoch);
        Check<NaValue<DateTimeOffset>>(DateTimeOffset.UnixEpoch);
        Check<NaValue<bool>>(true);
        Check<NaValue<char>>('Z');
        Check<NaValue<string>>("site");
        Check<Int128>(Int128.MaxValue - 1);
        Check<UInt128>(UInt128.MaxValue - 1);
        Check<NaInt<Int128>>(Int128.MaxValue - 1);
        Check<NaInt<UInt128>>(UInt128.MaxValue - 1);
        Check<decimal>(12.50m);
        Check<NaValue<decimal>>(12.50m);
        Check<DateOnly>(new DateOnly(2024, 2, 29));
        Check<NaValue<DateOnly>>(DateOnly.MinValue);
        Assert.Equal(Enum.GetValues<SeriesDataType>().Length, seen.Count);
    }
}
