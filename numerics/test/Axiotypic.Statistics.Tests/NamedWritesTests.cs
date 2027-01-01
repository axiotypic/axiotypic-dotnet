// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>Tests the names that say a call writes cut points or sorts its input, beside the calls they replace.</summary>
public sealed class NamedWritesTests
{
    private const double Tolerance = 1e-12;

    // The linear quantile at p is at position 3p: 0.3 and 2.7 for these probabilities, and 1 and 2 for two equal cuts.
    private static readonly double[] s_values = [0, 10, 20, 30];
    private static readonly double[] s_probabilities = [0.1, 0.9];
    private static readonly double[] s_requested = [3, 27];
    private static readonly double[] s_cuts = [10, 20];

    private static readonly Comparer<int> s_descending = Comparer<int>.Create(static (a, b) => b.CompareTo(a));

    [Fact]
    public void RequestedQuantilesLeaveTheProbabilitiesUnchangedForEveryInput()
    {
        double[] p = [0.1, 0.9];
        var q = new double[2];

        s_values.Quantiles(probabilities: p, destination: q);
        Check(q);

        ReadOnlySpan<double> span = s_values;
        span.Quantiles(probabilities: p, destination: q);
        Check(q);

        Span<double> writable = [0, 10, 20, 30];
        writable.Quantiles(probabilities: p, destination: q);
        Check(q);

        Strided().Quantiles(probabilities: p, destination: q);
        Check(q);

        double[] buffer = [-1, -1, -1];
        Strided().Quantiles(probabilities: p, destination: buffer.AsTensorSpan([2], [2]));
        Assert.Equal(-1, buffer[1]);
        Check([buffer[0], buffer[2]]);

        Check(new Series<double>(s_values).Quantiles(p));

        void Check(double[] actual)
        {
            Assert.Equal(s_requested, actual, (x, y) => Math.Abs(x - y) <= Tolerance);
            Assert.Equal(s_probabilities, p);
            Array.Clear(q);
        }
    }

    [Fact]
    public void WriteCutPointsWritesEquallySpacedCutsForEveryInput()
    {
        var q = new double[2];

        s_values.WriteCutPoints(q);
        Check(q);

        Stats.WriteCutPoints(s_values, destination: q);
        Check(q);

        ReadOnlySpan<double> span = s_values;
        span.WriteCutPoints(q);
        Check(q);

        Span<double> writable = [0, 10, 20, 30];
        writable.WriteCutPoints(q);
        Check(q);

        Strided().WriteCutPoints(q);
        Check(q);

        Stats.WriteCutPoints<double>([0, 10, 20, 30], q);
        Check(q);

        double[] buffer = [-1, -1, -1];
        Strided().WriteCutPoints(buffer.AsTensorSpan([2], [2]));
        Assert.Equal([10, -1, 20], buffer);

        Check(new Series<double>(s_values).Quantiles(n: 3));

        void Check(double[] actual)
        {
            Assert.Equal(s_cuts, actual, (x, y) => Math.Abs(x - y) <= Tolerance);
            Array.Clear(q);
        }
    }

    [Fact]
    public void WriteCutPointsConvertsToTheResultTypeAndUsesTheMethod()
    {
        int[] counts = [1, 2];
        int[] padded = [1, -1, 2];
        var tensor = padded.AsReadOnlyTensorSpan([2], [2]);
        var q = new float[1];

        counts.WriteCutPoints(q);
        Assert.Equal([1.5f], q);
        counts.WriteCutPoints(q, QuantileMethod.InvertedCdf);
        Assert.Equal([1f], q);

        tensor.WriteCutPoints(q);
        Assert.Equal([1.5f], q);
        tensor.WriteCutPoints(q.AsTensorSpan(), QuantileMethod.InvertedCdf);
        Assert.Equal([1f], q);
    }

    [Fact]
    public void WriteCutPointsKeepsTheRulesForMissingValuesOverlapAndErrors()
    {
        var q = new double[2];
        Stats.WriteCutPoints([1, double.NaN, 3], q);
        Assert.Equal([double.NaN, double.NaN], q);

        // The cuts replace the middle of the sample that they summarize.
        double[] overlapping = [0, 10, 20, 90];
        overlapping.WriteCutPoints(overlapping.AsSpan(0, 2));
        Assert.Equal([10, 20, 20, 90], overlapping);

        double[] data = [1, 2, 3, 4];
        _ = Assert.Throws<EmptySequenceException>(() => Stats.WriteCutPoints<double>([], q));
        _ = Assert.Throws<ArgumentException>("destination", () => data.WriteCutPoints([]));
        _ = Assert.Throws<ArgumentOutOfRangeException>("method", () => data.WriteCutPoints(q, (QuantileMethod)99));
        _ = Assert.Throws<NumericsArgumentException>("span", () =>
            data.AsReadOnlyTensorSpan([2, 2]).WriteCutPoints(q));
        _ = Assert.Throws<NumericsArgumentException>("destination", () =>
            data.AsReadOnlyTensorSpan().WriteCutPoints(data.AsTensorSpan([3], [0])));
        Assert.Equal([1, 2, 3, 4], data);
    }

    [Fact]
    public void ExistingQuantilesCallsStillWriteToTheirSecondArgument()
    {
        // This is the surprise that the new name avoids. Callers who rely on it must see no change.
        double[] p = [0.1, 0.9];
        s_values.Quantiles(p);
        Assert.Equal(s_cuts, p);

        p = [0.1, 0.9];
        Stats.Quantiles(s_values, destination: p);
        Assert.Equal(s_cuts, p);

        p = [0.1, 0.9];
        Strided().Quantiles(p);
        Assert.Equal(s_cuts, p);

        p = [0.1, 0.9];
        var q = new double[2];
        s_values.Quantiles(p, q);
        Assert.Equal(s_requested, q, (x, y) => Math.Abs(x - y) <= Tolerance);
        Assert.Equal(s_probabilities, p);
    }

    [Fact]
    public void OnlyTheMedianInPlaceSortsTheValues()
    {
        int[] values = [3, 1, 2];
        Assert.Equal(2, values.Median());
        Assert.Equal([3, 1, 2], values);

        Assert.Equal(2, Stats.MedianInPlace<int, int, Comparer<int>>(values, Comparer<int>.Default));
        Assert.Equal([1, 2, 3], values);

        int[] padded = [3, -1, 1, -1, 2];
        Assert.Equal(2, padded.AsReadOnlyTensorSpan([3], [2]).Median());
        Assert.Equal([3, -1, 1, -1, 2], padded);

        var view = padded.AsTensorSpan([3], [2]);
        Assert.Equal(2, Stats.MedianInPlace<int, int, Comparer<int>>(view, Comparer<int>.Default));
        Assert.Equal([1, -1, 2, -1, 3], padded);

        // The older name still sorts when a comparer is given.
        int[] older = [3, 1, 2];
        Assert.Equal(2, Stats.Median<int, int, Comparer<int>>(older, Comparer<int>.Default));
        Assert.Equal([1, 2, 3], older);
    }

    [Fact]
    public void MedianInPlaceFollowsTheComparer()
    {
        // In descending order the two middle values of 4, 3, 2, 1 are 3 and then 2.
        int[] values = [3, 1, 4, 2];
        Assert.Equal(3, Stats.MedianInPlace<int, int, Comparer<int>>(
            values, comparer: s_descending, median: MedianMethod.SmallerOfMiddleTwo));
        Assert.Equal([4, 3, 2, 1], values);

        int[] padded = [3, 0, 1, 0, 4, 0, 2];
        var view = padded.AsTensorSpan([4], [2]);
        Assert.Equal(2.5, Stats.MedianInPlace<int, double, Comparer<int>>(view, s_descending));
        Assert.Equal([4, 0, 3, 0, 2, 0, 1], padded);
    }

    [Fact]
    public void MedianInPlaceKeepsTheOrderWhenAValueIsMissing()
    {
        double[] values = [3, double.NaN, 1, 2];
        Assert.Equal(double.NaN, Stats.MedianInPlace<double, double, Comparer<double>>(
            values, Comparer<double>.Default));
        Assert.Equal([3, double.NaN, 1, 2], values);

        double[] padded = [3, -1, double.NaN, -1, 1];
        Assert.Equal(double.NaN, Stats.MedianInPlace<double, double, Comparer<double>>(
            padded.AsTensorSpan([3], [2]), Comparer<double>.Default));
        Assert.Equal([3, -1, double.NaN, -1, 1], padded);

        NaInt<int>[] counts = [3, NaInt<int>.Na, 1];
        Assert.True(Stats.MedianInPlace<NaInt<int>, NaInt<int>, Comparer<NaInt<int>>>(
            counts, Comparer<NaInt<int>>.Default).IsNa);
        Assert.Equal((NaInt<int>)3, counts[0]);
        Assert.True(counts[1].IsNa);
        Assert.Equal((NaInt<int>)1, counts[2]);
    }

    [Fact]
    public void MedianInPlaceThrowsBeforeItSortsWhenTheResultCannotBeMissing()
    {
        double[] values = [3, double.NaN, 1];
        _ = Assert.Throws<OverflowException>(() =>
            Stats.MedianInPlace<double, int, Comparer<double>>(values, Comparer<double>.Default));
        Assert.Equal([3, double.NaN, 1], values);

        double[] padded = [3, -1, double.NaN, -1, 1];
        _ = Assert.Throws<OverflowException>(() => Stats.MedianInPlace<double, int, Comparer<double>>(
            padded.AsTensorSpan([3], [2]), Comparer<double>.Default));
        Assert.Equal([3, -1, double.NaN, -1, 1], padded);
    }

    [Fact]
    public void AMedianThatDoesNotFitLeavesOnlyAStridedViewInItsOrder()
    {
        int[] values = [400, 1, 300];
        _ = Assert.Throws<OverflowException>(() =>
            Stats.MedianInPlace<int, byte, Comparer<int>>(values, Comparer<int>.Default));
        Assert.Equal([1, 300, 400], values);

        int[] neighbors = [400, 1, 300];
        _ = Assert.Throws<OverflowException>(() =>
            Stats.MedianInPlace<int, byte, Comparer<int>>(neighbors.AsTensorSpan(), Comparer<int>.Default));
        Assert.Equal([1, 300, 400], neighbors);

        int[] padded = [400, -1, 1, -1, 300];
        _ = Assert.Throws<OverflowException>(() => Stats.MedianInPlace<int, byte, Comparer<int>>(
            padded.AsTensorSpan([3], [2]), Comparer<int>.Default));
        Assert.Equal([400, -1, 1, -1, 300], padded);
    }

    [Fact]
    public void MedianInPlaceChecksItsArgumentsBeforeItSorts()
    {
        int[] values = [3, 1, 2, 4];
        _ = Assert.Throws<EmptySequenceException>(() =>
            Stats.MedianInPlace<int, int, Comparer<int>>(Span<int>.Empty, Comparer<int>.Default));
        _ = Assert.Throws<ArgumentNullException>("comparer", () =>
            Stats.MedianInPlace<int, int, Comparer<int>>(values, null!));
        _ = Assert.Throws<ArgumentOutOfRangeException>("median", () =>
            Stats.MedianInPlace<int, int, Comparer<int>>(values, Comparer<int>.Default, (MedianMethod)99));
        _ = Assert.Throws<NumericsArgumentException>("span", () =>
            Stats.MedianInPlace<int, int, Comparer<int>>(values.AsTensorSpan([2, 2]), Comparer<int>.Default));
        _ = Assert.Throws<NumericsArgumentException>("span", () =>
            Stats.MedianInPlace<int, int, Comparer<int>>(values.AsTensorSpan([3], [0]), Comparer<int>.Default));
        Assert.Equal([3, 1, 2, 4], values);

        var throws = Comparer<int>.Create(static (_, _) => throw new NotSupportedException());
        var error = Assert.Throws<InvalidOperationException>(() =>
            Stats.MedianInPlace<int, int, Comparer<int>>(values, throws));
        _ = Assert.IsType<NotSupportedException>(error.InnerException);

        // The sort takes this exception as the sign of an inconsistent comparer.
        int[] ranks = [];
        var outOfRange = Comparer<int>.Create((a, b) => ranks[a].CompareTo(ranks[b]));
        _ = Assert.Throws<ArgumentException>(() =>
            Stats.MedianInPlace<int, int, Comparer<int>>([3, 1, 2, 4], outOfRange));
    }

    /// <summary>The same four values, each followed by one that the view skips.</summary>
    private static ReadOnlyTensorSpan<double> Strided()
    {
        double[] padded = [0, -1, 10, -1, 20, -1, 30];
        return padded.AsReadOnlyTensorSpan([4], [2]);
    }
}
