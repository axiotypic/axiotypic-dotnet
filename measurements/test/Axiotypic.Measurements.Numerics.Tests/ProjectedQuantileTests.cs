// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Testing;

namespace Axiotypic.Measurements.Numerics.Tests;

/// <summary>
/// Selection and its fallback sort must agree with sorting a copy of the column, even when equal values have
/// different representations.
/// </summary>
public class ProjectedQuantileTests
{
    private static readonly DefinitionId Id = new("score", 1);

    private static readonly double[] Probabilities = [0, 0.01, 0.1, 0.25, 0.5, 0.75, 0.9, 0.99, 1];

    public static TheoryData<int> Lengths => [.. Enumerable.Range(1, 40), 63, 100, 257, 1_000];

    [Fact]
    public void ObservedAndLinearMediansDifferForTwoNumbers()
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Interval, new NumericDomain<double>(0, 2));
        var column = MeasuredColumn.Project(definition, [1.0, 2.0, 0.0], [true, true, false], "x", MissingRowHandling.Omit);
        Assert.True(column.TryObservedQuantile(probability: 0.5, out var observed));
        Assert.Equal(1.0, observed);
        Assert.True(column.TryQuantile(0.5, out var original));
        Assert.Equal(original, observed);
        Assert.Equal(column.Values.Quantile(0.5, QuantileMethod.InvertedCdf), observed);
        Assert.Equal(1.5, column.Values.Quantile(0.5, QuantileMethod.Linear));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => column.TryObservedQuantile(double.NaN, out _));
        Assert.Throws<ArgumentNullException>("column", () => ProjectedStatistics.TryObservedQuantile<int>(null!, 0.5, out _));
    }

    [Fact]
    public void ObservedMedianUsesDeclaredCategoryOrderEvenWhenCodesRunBackwards()
    {
        var definition = Variable.Categorical(Id, MeasurementScale.Ordinal,
            new Category<int>("low", 40, "Low"), new Category<int>("high", 10, "High"));
        var column = MeasuredColumn.Bind(definition, [10, 40], "rating");
        Assert.True(column.TryObservedQuantile(0.5, out var observed));
        Assert.Equal(40, observed);
        Assert.True(column.TryQuantile(0.5, out var original));
        Assert.Equal(original, observed);
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void IntegerQuantilesMatchASortedCopy(int length)
    {
        foreach (var pattern in Enum.GetValues<Pattern>())
        {
            var random = new Pcg64Dxsm((ulong)((length * 31) + (int)pattern));
            var values = Generate(length, pattern, () => random.NextInt32(-1_000, 1_000));
            AssertMatchesSort(values, (x, y) => x == y);
            AssertMatchesSort(Array.ConvertAll(values, v => (ulong)(v + 1_000)), (x, y) => x == y);
            AssertMatchesSort(Array.ConvertAll(values, v => (short)v), (x, y) => x == y);
        }
    }

    [Fact]
    public void EveryNumericTypeOfASeriesMatchesASortedCopy()
    {
        var random = new Pcg64Dxsm(43);
        var values = Generate(200, Pattern.Random, () => random.NextInt32(int.MinValue, int.MaxValue));
        Check<sbyte>();
        Check<byte>();
        Check<short>();
        Check<ushort>();
        Check<int>();
        Check<uint>();
        Check<long>();
        Check<ulong>();
        Check<Int128>();
        Check<UInt128>();
        Check<char>();
        Check<DateTime64>();
        Check<float>();
        Check<double>();
        Check<decimal>();
        AssertMatchesSort(Array.ConvertAll(values, v => (Half)(v >> 16)), (x, y) => x == y);

        // The truncated bits of the narrow and unsigned types fill their whole range.
        void Check<T>() where T : INumber<T> => AssertMatchesSort(Array.ConvertAll(values, T.CreateTruncating), (x, y) => x == y);
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void FloatingQuantilesKeepTheZeroASortKeeps(int length)
    {
        foreach (var pattern in Enum.GetValues<Pattern>())
        {
            var random = new Pcg64Dxsm((ulong)((length * 37) + (int)pattern));

            // A third of the values are zeros of either sign, so a zero is often selected among others.
            var values = Generate(length, pattern, () => random.NextInt32(0, 3) switch
            {
                0 => random.NextInt32(0, 2) == 0 ? 0.0 : -0.0,
                1 => Math.ScaleB(random.NextDouble() - 0.5, random.NextInt32(-20, 20)),
                _ => random.NextInt32(-3, 4),
            });

            AssertMatchesSort(values, (x, y) => BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y));
            AssertMatchesSort(
                Array.ConvertAll(values, v => (float)v),
                (x, y) => BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y));
        }
    }

    [Theory]
    [MemberData(nameof(Lengths))]
    public void DecimalQuantilesKeepTheScaleASortKeeps(int length)
    {
        foreach (var pattern in Enum.GetValues<Pattern>())
        {
            var random = new Pcg64Dxsm((ulong)((length * 41) + (int)pattern));

            // Equal values with different scales and signs of zero.
            var values = Generate(length, pattern, () => random.NextInt32(0, 6) switch
            {
                0 => 1m,
                1 => 1.0m,
                2 => 1.00m,
                3 => random.NextInt32(0, 2) == 0 ? 0m : -0.0m,
                _ => random.NextInt32(-5, 6) / 2m,
            });

            AssertMatchesSort(values, (x, y) => decimal.GetBits(x).AsSpan().SequenceEqual(decimal.GetBits(y)));
        }
    }

    [Fact]
    public void TiedDecimalsNeedOnlyOneWorkingCopy()
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<decimal>(1, 1));
        var values = Enumerable.Range(0, 1024).Select(i => i % 2 == 0 ? 1m : 1.00m).ToArray();
        var column = MeasuredColumn.Bind(definition, values, "score");
        var bytes = AllocationCounter.Allocated(() =>
        {
            Assert.True(column.TryQuantile(0.5, out var value));
            return value;
        });
        // Allow the working array, the boxed result and fixed overhead.
        Assert.InRange(bytes, 0, (values.Length * sizeof(decimal)) + 1024);
    }

    private enum Pattern
    {
        Random,
        Ascending,
        Descending,
        Constant,
        OrganPipe,
    }

    private static T[] Generate<T>(int length, Pattern pattern, Func<T> next)
        where T : INumber<T>
    {
        var values = new T[length];
        for (var i = 0; i < length; i++)
        {
            values[i] = next();
        }

        switch (pattern)
        {
            case Pattern.Ascending:
                Array.Sort(values);
                break;
            case Pattern.Descending:
                Array.Sort(values);
                Array.Reverse(values);
                break;
            case Pattern.Constant:
                Array.Fill(values, values[0]);
                break;
            case Pattern.OrganPipe:
                Array.Sort(values);
                var pipe = new T[length];
                for (var i = 0; i < length; i++)
                {
                    pipe[i % 2 == 0 ? i / 2 : length - 1 - (i / 2)] = values[i];
                }

                values = pipe;
                break;
        }

        return values;
    }

    private static void AssertMatchesSort<T>(T[] values, Func<T, T, bool> storedAlike)
        where T : notnull, INumber<T>
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<T>(values.Min()!, values.Max()!));
        var column = MeasuredColumn.Bind(definition, values, "score");
        var sorted = values.ToArray();
        Array.Sort(sorted);

        var probabilities = Probabilities.Concat(Enumerable.Range(1, values.Length).Select(k => (double)k / values.Length));
        foreach (var probability in probabilities)
        {
            var rank = Math.Max(1, (int)Math.Ceiling(probability * values.Length));
            Assert.True(column.TryQuantile(probability, out var value));
            Assert.True(storedAlike(sorted[rank - 1], value), $"p = {probability}, n = {values.Length}");
        }
    }
}
