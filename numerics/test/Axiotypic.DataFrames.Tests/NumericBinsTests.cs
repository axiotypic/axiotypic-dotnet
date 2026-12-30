// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class NumericBinsTests
{
    private static readonly ColumnRef<NaInt<int>> s_age = Col.Named<NaInt<int>>("age");
    private static readonly ColumnRef<NaValue<string>> s_band = Col.Named<NaValue<string>>("age_band");

    private static ReadOnlyDataFrame Ages(params NaInt<int>[] ages) =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(ages, "age"));

    [Fact]
    public void AgesOutsideClosedEndsAreAnErrorThatNamesTheRowAndTheColumn()
    {
        var bins = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left);
        var people = Ages(15, 24, 14, 25, NaInt<int>.Na);

        var error = Assert.Throws<InvalidOperationException>(() => people.WithColumn(s_age.Bin(s_band, bins)));

        Assert.Contains("Row 2 of column 'age' holds 14", error.Message, StringComparison.Ordinal);
        Assert.Contains("from 15 to 35", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Ages(35).WithColumn(s_age.Bin(s_band, bins)));
    }

    [Fact]
    public void OpenEndsKeepEveryAgeAndAMissingAgeStaysMissing()
    {
        var bins = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left, openEnds: true);
        var people = Ages(14, 15, 24, 25, NaInt<int>.Na);

        var column = Assert.IsType<ReadOnlySeries<NaValue<string>>>(people.WithColumn(s_age.Bin(s_band, bins)).Column(s_band));

        Assert.Equal<NaValue<string>>(["below 15", "15–24", "15–24", "25–34", NaValue<string>.Na], column.ToArray());
        Assert.True(column.IsOrdinal);
        Assert.Equal<NaValue<string>>(["below 15", "15–24", "25–34", "35 and over"], column.Categories.ToArray());
        Assert.Equal(4, bins.Count);
        Assert.Equal([15.0, 25, 35], bins.Edges);
        Assert.Equal(ClosedSide.Left, bins.Closed);
        Assert.True(bins.HasOpenEnds);
        Assert.True(bins.HoldsWholeNumbers);
    }

    [Fact]
    public void TheSameBinsGiveAnotherFrameTheSameCategories()
    {
        var bins = NumericBins.FromWholeNumbers([15, 25, 35], ClosedSide.Left, openEnds: true);
        var expression = s_age.Bin(s_band, bins);
        var training = Ages(14, 24, 40).WithColumn(expression);
        var later = Ages(40, 14).WithColumn(expression);
        var rebuilt = NumericBins.FromWholeNumbers(
            [.. bins.Edges.Select(edge => (int)edge)], bins.Closed, bins.HasOpenEnds);

        Assert.Equal<NaValue<string>>(["35 and over", "below 15"], later.Column(s_band).ToArray());
        Assert.Equal(later.Column(s_band).ToArray(), Ages(40, 14).WithColumn(s_age.Bin(s_band, rebuilt)).Column(s_band).ToArray());

        // Appending needs the same categories in the same order, including those with no rows.
        var all = training.AppendRows(later);
        Assert.Equal([2, 1, 0, 2], ((ReadOnlySeries<NaValue<string>>)all.Column(s_band)).CategoryCounts());
        Assert.Equal<NaValue<string>>(["below 15", "15–24", "35 and over"],
            all.SortRows(s_band.Ascending(MissingPlacement.Last)).DistinctRows(DuplicateRetention.First, s_band).Column(s_band).ToArray());
    }

    [Fact]
    public void NamesSayWhichEdgeBelongsToAnInterval()
    {
        Assert.Equal<NaValue<string>>(["below 0.1", "0.1 to under 2.5", "2.5 and over"],
            NumericBins.FromEdges([0.1, 2.5], ClosedSide.Left, openEnds: true).Categories.ToArray());
        Assert.Equal<NaValue<string>>(["0.1 and below", "over 0.1 to 2.5", "over 2.5"],
            NumericBins.FromEdges([0.1, 2.5], ClosedSide.Right, openEnds: true).Categories.ToArray());
        Assert.Equal<NaValue<string>>(["15 and below", "16–25", "over 25"],
            NumericBins.FromWholeNumbers([15, 25], ClosedSide.Right, openEnds: true).Categories.ToArray());
        Assert.Equal<NaValue<string>>(["-5 to -1", "0", "1–2"],
            NumericBins.FromWholeNumbers([-5, 0, 1, 3], ClosedSide.Left).Categories.ToArray());
        Assert.Equal<NaValue<string>>(["-2147483648 to 2147483646"],
            NumericBins.FromWholeNumbers([int.MinValue, int.MaxValue], ClosedSide.Left).Categories.ToArray());
        Assert.Equal<NaValue<string>>(["0 to under 1"], NumericBins.FromEdges([-0.0, 1], ClosedSide.Left).Categories.ToArray());
    }

    [Fact]
    public void NamesDoNotDependOnTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal<NaValue<string>>(["-0.5 to under 2.5"], NumericBins.FromEdges([-0.5, 2.5], ClosedSide.Left).Categories.ToArray());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void ReplacementNamesKeepTheEdgesAndLeaveTheFirstBinsUnchanged()
    {
        var bins = NumericBins.FromWholeNumbers([7, 9, 11], ClosedSide.Left);
        var named = bins.WithNames("passive", "promoter");

        Assert.Equal<NaValue<string>>(["7–8", "9–10"], bins.Categories.ToArray());
        Assert.Equal<NaValue<string>>(["passive", "promoter"], Ages(8, 9).WithColumn(s_age.Bin(s_band, named)).Column(s_band).ToArray());
        Assert.Equal(bins.Edges, named.Edges);
        Assert.True(named.HoldsWholeNumbers);
        Assert.Throws<ArgumentException>("names", () => bins.WithNames("one"));
        Assert.Throws<ArgumentException>("names", () => bins.WithNames("one", "one"));
        Assert.Throws<ArgumentException>("names", () => bins.WithNames("one", " "));
        Assert.Throws<ArgumentException>("names", () => bins.WithNames("one", null!));
    }

    [Fact]
    public void WholeNumberNamesRefuseAFraction()
    {
        var age = Col.Named<double>("age");
        var bins = NumericBins.FromWholeNumbers([15, 25], ClosedSide.Left, openEnds: true);
        var whole = DataFrame.Create(Series.Create([14.0, 24, double.NaN], "age")).WithColumn(age.Bin(s_band, bins));
        Assert.Equal<NaValue<string>>(["below 15", "15–24", default], whole.Column(s_band).ToArray());

        var error = Assert.Throws<InvalidOperationException>(
            () => DataFrame.Create(Series.Create([24.0, 24.5], "age")).WithColumn(age.Bin(s_band, bins)));
        Assert.Contains("Row 1 of column 'age' holds 24.5", error.Message, StringComparison.Ordinal);

        // Infinity is not a whole number. Bins with ordinary names and open ends take it.
        var infinite = DataFrame.Create(Series.Create([double.NegativeInfinity, double.PositiveInfinity], "age"));
        Assert.Throws<InvalidOperationException>(() => infinite.WithColumn(age.Bin(s_band, bins)));
        Assert.Equal<NaValue<string>>(["below 15", "15 and over"], infinite.WithColumn(
            age.Bin(s_band, NumericBins.FromEdges([15], ClosedSide.Left, openEnds: true))).Column(s_band).ToArray());
    }

    [Fact]
    public void InvalidEdgesAreRefused()
    {
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([1], ClosedSide.Left));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([], ClosedSide.Left, openEnds: true));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([1, 1], ClosedSide.Left));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([-0.0, 0.0], ClosedSide.Left));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([2, 1], ClosedSide.Left));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([1, double.NaN], ClosedSide.Left));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromEdges([1, double.PositiveInfinity], ClosedSide.Left));
        Assert.Throws<ArgumentOutOfRangeException>("closed", () => NumericBins.FromEdges([1, 2], (ClosedSide)2));
        Assert.Throws<ArgumentException>("edges", () => NumericBins.FromWholeNumbers([2, 1], ClosedSide.Left));
    }

    [Fact]
    public void OnlyNumericColumnsHaveBins()
    {
        var bins = NumericBins.FromEdges([1, 2], ClosedSide.Left);
        Assert.Throws<ArgumentException>("column", () => Col.Named<char>("code").Bin(s_band, bins));
        Assert.Throws<ArgumentNullException>("destination", () => s_age.Bin(null!, bins));
        Assert.Throws<ArgumentNullException>("bins", () => s_age.Bin(s_band, null!));
        Assert.Throws<ArgumentNullException>("column", () => ((ColumnRef<NaValue<decimal>>)null!).Bin(s_band, bins));
    }

    [Fact]
    public void ACallerCannotChangeTheEdgesOrNames()
    {
        double[] edges = [1, 2, 3];
        var bins = NumericBins.FromEdges(edges, ClosedSide.Left);
        edges[0] = 0;
        Assert.Equal([1.0, 2, 3], bins.Edges);
        Assert.Throws<NotSupportedException>(() => ((IList<double>)bins.Edges)[0] = 0);
    }

    [Fact]
    public void ANumberedScaleKeepsItsOwnCategoriesAndLabelsOutOfTheBins()
    {
        var score = Col.Named<int>("score");
        var source = Series.Create([0, 6, 7, 10], "score", CategorySet.CreateOrdered(Enumerable.Range(0, 11).ToArray()));
        source.ValueLabels.Add(0, "Not at all likely");
        var bins = NumericBins.FromWholeNumbers([0, 7, 9, 11], ClosedSide.Left).WithNames("detractor", "passive", "promoter");

        var column = DataFrame.Create(source).WithColumn(score.Bin(s_band, bins)).Column(s_band);

        Assert.Equal<NaValue<string>>(["detractor", "detractor", "passive", "promoter"], column.ToArray());
        Assert.False(column.HasValueLabels);
    }

    [Fact]
    public void LargeIntegersAreNotRoundedAcrossAnEdge()
    {
        // As a double, 2⁵³ + 1 is 2⁵³, and so is each edge here.
        const long Edge = 1L << 53;
        Check<long>([Edge - 1, Edge, Edge + 1], [0, 1, 1], [0, 0, 1], Edge);
        Check<ulong>([Edge - 1, Edge, Edge + 1], [0, 1, 1], [0, 0, 1], Edge);
        Check<NaInt<long>>([Edge - 1, Edge, Edge + 1], [0, 1, 1], [0, 0, 1], Edge);
        Check<NaInt<ulong>>([Edge - 1, Edge, Edge + 1], [0, 1, 1], [0, 0, 1], Edge);
        Check<Int128>([-Edge - 1, -Edge, -Edge + 1], [0, 1, 1], [0, 0, 1], -Edge);

        // The largest long rounds up to 2⁶³, which it does not reach.
        Check<long>([long.MaxValue], [0], [0], Math.ScaleB(1, 63));
        Check<long>([long.MinValue], [1], [0], -Math.ScaleB(1, 63));
        Check<UInt128>([UInt128.MaxValue], [0], [0], Math.ScaleB(1, 128));
        Check<NaInt<UInt128>>([UInt128.MaxValue - 1], [0], [0], Math.ScaleB(1, 128));
        Check<NaInt<Int128>>([Int128.MinValue], [1], [0], -Math.ScaleB(1, 127));
    }

    [Fact]
    public void EveryNumericTypeUsesTheSameEdges()
    {
        CheckSmall<sbyte>();
        CheckSmall<byte>();
        CheckSmall<short>();
        CheckSmall<ushort>();
        CheckSmall<int>();
        CheckSmall<uint>();
        CheckSmall<long>();
        CheckSmall<ulong>();
        CheckSmall<Int128>();
        CheckSmall<UInt128>();
        CheckSmall<Half>();
        CheckSmall<float>();
        CheckSmall<double>();
        CheckSmall<decimal>();
        CheckSmall<NaInt<sbyte>>();
        CheckSmall<NaInt<byte>>();
        CheckSmall<NaInt<short>>();
        CheckSmall<NaInt<ushort>>();
        CheckSmall<NaInt<uint>>();
        CheckSmall<NaInt<long>>();
        CheckSmall<NaInt<ulong>>();
        CheckSmall<NaInt<Int128>>();
        CheckSmall<NaInt<UInt128>>();
        CheckSmall<NaFloat<Half>>();
        CheckSmall<NaFloat<float>>();
        CheckSmall<NaFloat<double>>();

        static void CheckSmall<T>() where T : struct, INumberBase<T> =>
            Check<T>([T.CreateChecked(14), T.CreateChecked(15), T.CreateChecked(16)], [0, 1, 1], [0, 0, 1], 15);
    }

    [Fact]
    public void ADecimalIsComparedWithTheDecimalThatTheEdgeShows()
    {
        // As a double, 0.1 is a little more than one tenth.
        Check([0.0999999999999999999999999999m, 0.1m, 0.1000000000000000000000000001m], [0, 1, 1], [0, 0, 1], 0.1);
        Check([24.99999999999999999999999999m, 25m, 25.000m], [0, 1, 1], [0, 0, 0], 25);
        Check([17.33333333333333m, 17.333333333333332m, 17.33333333333334m], [0, 1, 1], [0, 0, 1], 17.333333333333332);

        // These edges are outside the range of a decimal.
        Check([decimal.MaxValue], [0], [0], 1e30);
        Check([decimal.MinValue], [1], [1], -1e30);

        var fee = Col.Named<NaValue<decimal>>("fee");
        var bins = NumericBins.FromEdges([0.1, 12.5], ClosedSide.Left, openEnds: true);
        NaValue<decimal>[] fees = [0m, default, 0.1m, 12.50m];
        var column = DataFrame.Create(Series.Create(fees, name: "fee")).WithColumn(fee.Bin(s_band, bins)).Column(s_band);
        Assert.Equal<NaValue<string>>(["below 0.1", default, "0.1 to under 12.5", "12.5 and over"], column.ToArray());

        var closed = NumericBins.FromEdges([-1e30, 0, 1e30], ClosedSide.Left);
        Assert.Equal<NaValue<string>>(["-1000000000000000019884624838656 to under 0", "0 to under 1000000000000000019884624838656"], DataFrame.Create(
            Series.Create([decimal.MinValue, decimal.MaxValue], "fee")).WithColumn(
            Col.Named<decimal>("fee").Bin(s_band, closed)).Column(s_band).ToArray());
        Assert.Throws<InvalidOperationException>(() => DataFrame.Create(Series.Create<NaValue<decimal>>([0m], name: "fee"))
            .WithColumn(fee.Bin(s_band, NumericBins.FromEdges([0.1, 1], ClosedSide.Left))));
    }

    [Fact]
    public void AnEdgeWithMoreDigitsThanADecimalKeepsItsPlace()
    {
        // As decimals, these edges round to 0, 1E-28, 1.234567E-22 and -1E-28.
        const decimal Step = 0.0000000000000000000000000001m;
        Check([-Step, 0m, Step], [0, 0, 1], [0, 0, 1], 1e-30);
        Check([-Step, 0m, Step], [0, 1, 1], [0, 1, 1], -1e-30);
        Check([0m, Step, 2 * Step], [0, 1, 1], [0, 1, 1], 0.9e-28);
        Check([0m, Step, 2 * Step], [0, 0, 1], [0, 0, 1], 1.1e-28);
        Check([0m, Step, 2 * Step], [0, 1, 1], [0, 0, 1], 1e-28);
        Check([1234567 * Step, 1234568 * Step], [0, 1], [0, 1], 1.2345674e-22);
        Check([1234567 * Step, 1234568 * Step], [0, 1], [0, 1], 1.2345676e-22);
        Check([-2 * Step, -Step, 0m], [0, 0, 1], [0, 0, 1], -0.9e-28);
        Check([0m], [0], [0], double.Epsilon);

        var fee = Col.Named<NaValue<decimal>>("fee");
        var bins = NumericBins.FromEdges([1e-30, 1], ClosedSide.Left);
        var error = Assert.Throws<InvalidOperationException>(() => DataFrame.Create(Series.Create<NaValue<decimal>>([0m], name: "fee"))
            .WithColumn(fee.Bin(s_band, bins)));
        Assert.Contains("They go from 1E-30 to 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AWholeEdgeIsTheSameNumberForEveryType()
    {
        // The shortest digits of 2^63 are 9.223372036854776E+18, which is 192 more.
        var edge = Math.ScaleB(1, 63);
        Check([9223372036854775807UL, 9223372036854775808UL, 9223372036854775809UL], [0, 1, 1], [0, 0, 1], edge);
        Check([9223372036854775807m, 9223372036854775807.9m, 9223372036854775808m, 9223372036854775808.1m], [0, 0, 1, 1], [0, 0, 0, 1], edge);
        Check([(Int128)edge - 1, (Int128)edge], [0, 1], [0, 0], edge);
        Check([decimal.MaxValue], [0], [0], Math.ScaleB(1, 96));
        Check([decimal.MinValue], [1], [1], -Math.ScaleB(1, 96));

        Assert.Equal<NaValue<string>>(["below 9223372036854775808", "9223372036854775808 and over"],
            NumericBins.FromEdges([edge], ClosedSide.Left, openEnds: true).Categories.ToArray());

        // No integer type of a series goes past 2^128, so a larger edge keeps its short form.
        Assert.Equal<NaValue<string>>(["340282366920938463463374607431768211456 to under 1E+300"],
            NumericBins.FromEdges([Math.ScaleB(1, 128), 1e300], ClosedSide.Left).Categories.ToArray());
    }

    [Fact]
    public void BinsSurviveJsonAndAnEmptyFrame()
    {
        var bins = NumericBins.FromWholeNumbers([15, 25], ClosedSide.Left, openEnds: true);
        var frame = Ages(14, NaInt<int>.Na).WithColumn(s_age.Bin(s_band, bins));
        var options = DataFrameJsonSharedOptions.SourceGenerated;
        var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(JsonSerializer.Serialize(frame, options), options)!;
        var column = Assert.IsType<ReadOnlySeries<NaValue<string>>>(copy.Column(s_band));
        Assert.Equal<NaValue<string>>(["below 15", default], column.ToArray());
        Assert.Equal(bins.Categories.ToArray(), column.Categories.ToArray());
        Assert.True(column.Categories.IsOrdered);

        var empty = Assert.IsType<ReadOnlySeries<NaValue<string>>>(Ages().WithColumn(s_age.Bin(s_band, bins)).Column(s_band));
        Assert.Equal(0, empty.Length);
        Assert.Equal(3, empty.Categories.Count);
    }

    private static void Check<T>(T[] values, int[] left, int[] right, double edge)
        where T : struct, INumberBase<T>
    {
        var x = Col.Named<T>("x");
        var frame = DataFrame.Create(Series.Create(values, name: "x"));
        foreach (var (side, expected) in new[] { (ClosedSide.Left, left), (ClosedSide.Right, right) })
        {
            var bins = NumericBins.FromEdges([edge], side, openEnds: true).WithNames("low", "high");
            var column = (ReadOnlySeries<NaValue<string>>)frame.WithColumn(x.Bin(s_band, bins)).Column(s_band);
            Assert.Equal([.. expected.Select(code => (NaInt<int>)code)], column.CategoryCodes().ToArray());
        }
    }
}
