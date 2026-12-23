// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class SelectionTests
{
    // Lengths on each side of the one that is sorted at once, up to several partitions.
    private static readonly int[] s_lengths = [1, 2, 3, 31, 32, 33, 34, 63, 100, 101, 1_000, 1_001];

    [Fact]
    [Trait("Tier", "Slow")]
    public void Place_PutsTheElementsWhereASortWould()
    {
        foreach (var length in s_lengths)
        {
            foreach (var (name, values) in Samples(length))
            {
                var sorted = values.Order().ToArray();

                foreach (var upper in Positions(length))
                {
                    AssertPlaced(name, values, sorted, upper, upper, partitions: null);
                    AssertPlaced(name, values, sorted, Math.Max(0, upper - 1), upper, partitions: null);
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Place_SortsWhatRemains_WhenNoPartitionsAreLeft(int partitions)
    {
        foreach (var (name, values) in Samples(1_000))
        {
            var sorted = values.Order().ToArray();

            foreach (var upper in Positions(values.Length))
            {
                AssertPlaced(name, values, sorted, Math.Max(0, upper - 1), upper, partitions);
            }
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(MedianMethod.MeanOfMiddleTwo)]
    [InlineData(MedianMethod.SmallerOfMiddleTwo)]
    [InlineData(MedianMethod.LargerOfMiddleTwo)]
    public void Median_IsThatOfTheSortedValues_ForEveryNumberType(MedianMethod method)
    {
        AssertMedian<sbyte>(method);
        AssertMedian<byte>(method);
        AssertMedian<short>(method);
        AssertMedian<ushort>(method);
        AssertMedian<int>(method);
        AssertMedian<uint>(method);
        AssertMedian<long>(method);
        AssertMedian<ulong>(method);
        AssertMedian<Int128>(method);
        AssertMedian<UInt128>(method);
        AssertMedian<BigInteger>(method);
        AssertMedian<decimal>(method);
        AssertMedian<Half>(method);
        AssertMedian<BFloat16>(method);
        AssertMedian<float>(method);
        AssertMedian<double>(method);
        AssertMedian<NaInt<int>>(method);
        AssertMedian<NaInt<long>>(method);
        AssertMedian<NaFloat<float>>(method);
        AssertMedian<NaFloat<double>>(method);

        static void AssertMedian<T>(MedianMethod method)
            where T : struct, INumber<T>
        {
            foreach (var length in s_lengths)
            {
                foreach (var (name, sample) in Samples(length))
                {
                    // Every type holds these values exactly.
                    var values = sample.Select(value => T.CreateChecked(value % 100)).ToArray();
                    var sorted = values.Order().ToArray();
                    var actual = SpanPrimitives.Median<T, double>(values, method);

                    // The form with a comparer sorts all of its input.
                    var expected = SpanPrimitives.Median<T, double, Comparer<T>>(sorted, Comparer<T>.Default, method);
                    Assert.True(expected == actual, $"{typeof(T)}, {name}, {length}: {actual}, not {expected}");
                }
            }
        }
    }

    [Theory]
    [InlineData(QuantileMethod.Linear)]
    [InlineData(QuantileMethod.InvertedCdf)]
    [InlineData(QuantileMethod.AveragedInvertedCdf)]
    [InlineData(QuantileMethod.ClosestObservation)]
    [InlineData(QuantileMethod.InterpolatedInvertedCdf)]
    [InlineData(QuantileMethod.Hazen)]
    [InlineData(QuantileMethod.Weibull)]
    [InlineData(QuantileMethod.MedianUnbiased)]
    [InlineData(QuantileMethod.NormalUnbiased)]
    public void Quantile_IsTheSameAloneAsAmongOthers(QuantileMethod method)
    {
        double[] probabilities = [0.0, 1e-9, 0.1, 0.25, 1.0 / 3.0, 0.5, 0.75, 0.9, 0.999, 1.0];
        var together = new double[probabilities.Length];

        foreach (var length in s_lengths)
        {
            foreach (var (name, sample) in Samples(length))
            {
                // This many quantiles come from sorted values.
                var values = sample.Select(value => value / 3.0).ToArray();
                SpanPrimitives.Quantiles(values, probabilities, together, method);

                for (var i = 0; i < probabilities.Length; i++)
                {
                    var alone = SpanPrimitives.Quantile(values, probabilities[i], method);
                    Assert.True(together[i] == alone,
                        $"{name}, {length}, {probabilities[i]}: {alone}, not {together[i]}");
                }

                // These come from selections, one after another, that start where the last one ended.
                foreach (var few in new[] { probabilities[..4], probabilities[3..7], probabilities[6..], [0.2, 0.2, 0.2001] })
                {
                    var selected = new double[few.Length];
                    SpanPrimitives.Quantiles(values, few, selected, method);
                    Assert.Equal(few.Select(p => SpanPrimitives.Quantile(values, p, method)), selected);
                }

                // The order of the probabilities does not matter.
                var descending = new double[3];
                SpanPrimitives.Quantiles(values, [0.75, 0.5, 0.25], descending, method);
                var summary = SpanPrimitives.Describe<double>(values, method);
                Assert.Equal([summary.UpperQuartile, summary.Median, summary.LowerQuartile], descending);
                Assert.Equal(values.Min(), summary.Minimum);
                Assert.Equal(values.Max(), summary.Maximum);
            }
        }
    }

    private static void AssertPlaced(string name, int[] values, int[] sorted, int lower, int upper, int? partitions)
    {
        var actual = (int[])values.Clone();

        if (partitions is { } limit)
        {
            Selection.Place<int>(actual, lower, upper, limit);
        }
        else
        {
            Selection.Place<int>(actual, lower, upper);
        }

        Assert.True(sorted[lower] == actual[lower] && sorted[upper] == actual[upper],
            $"{name}, {values.Length}: wrong element at {lower} or {upper}");
        Assert.Equal(sorted, actual.Order());
    }

    private static IEnumerable<int> Positions(int length)
    {
        return new[] { 0, 1, length / 10, length / 2, length - 2, length - 1 }
            .Where(position => position >= 0 && position < length).Distinct();
    }

    private static IEnumerable<(string Name, int[] Values)> Samples(int length)
    {
        var rng = new Pcg64Dxsm((ulong)length);

        yield return ("random", [.. Enumerable.Range(0, length).Select(_ => (int)(rng.NextUInt32() >> 1))]);
        yield return ("ascending", [.. Enumerable.Range(0, length)]);
        yield return ("descending", [.. Enumerable.Range(0, length).Reverse()]);
        yield return ("constant", [.. Enumerable.Repeat(7, length)]);
        yield return ("two values", [.. Enumerable.Range(0, length).Select(_ => (int)(rng.NextUInt32() % 2))]);
        yield return ("five values", [.. Enumerable.Range(0, length).Select(_ => (int)(rng.NextUInt32() % 5))]);
        yield return ("rising and falling", [.. Enumerable.Range(0, length).Select(i => Math.Min(i, length - i))]);
    }
}
