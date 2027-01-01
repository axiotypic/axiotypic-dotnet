// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

public sealed class VectorKernelsTests
{
    [Fact]
    public void ArithmeticMatchesTheScalarOperatorsWithEitherOperandBroadcastOnBothPaths()
    {
        var random = new Philox(3);
        for (var length = 1; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            foreach (var (xLength, yLength) in new[] { (length, length), (1, length), (length, 1) })
            {
                var x = Values(random, xLength);
                var y = Values(random, yLength);
                var actual = new double[length];
                double At(double[] values, int i) => values[values.Length == 1 ? 0 : i];
                void Check(Func<double, double, double> expected)
                {
                    for (var i = 0; i < length; i++)
                    {
                        Assert.Equal(expected(At(x, i), At(y, i)), actual[i]);
                    }
                }

                VectorKernels.Add(x, y, actual);
                Check((a, b) => a + b);
                VectorKernels.Subtract(x, y, actual);
                Check((a, b) => a - b);
                VectorKernels.Multiply(x, y, actual);
                Check((a, b) => a * b);
                VectorKernels.Divide(x, y, actual);
                Check((a, b) => a / b);
                if (xLength == length)
                {
                    VectorKernels.Negate(x, actual);
                    Check((a, _) => -a);
                }
            }
        }
    }

    [Fact]
    public void AccumulationMatchesScalarUpdatesOnBothPaths()
    {
        var random = new Philox(4);
        for (var length = 1; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            var upstream = Values(random, length);
            foreach (var (targetLength, factorLength) in new[] { (length, length), (length, 1) })
            {
                var start = Values(random, targetLength);
                var factor = Values(random, factorLength);
                var (sum, difference, product) = (start.ToArray(), start.ToArray(), start.ToArray());
                for (var i = 0; i < length; i++)
                {
                    sum[i] += upstream[i];
                    difference[i] -= upstream[i];
                    product[i] += upstream[i] * factor[factorLength == 1 ? 0 : i];
                }

                var actual = start.ToArray();
                VectorKernels.Accumulate(actual, upstream);
                Assert.Equal(sum, actual);
                actual = start.ToArray();
                VectorKernels.AccumulateNegated(actual, upstream);
                Assert.Equal(difference, actual);
                actual = start.ToArray();
                VectorKernels.AccumulateProduct(actual, upstream, factor);
                Assert.Equal(product, actual);
            }
        }
    }

    // Any order gives the exact sum of integers.
    [Fact]
    public void ASingleTargetReceivesTheSumOfEveryElement()
    {
        for (var length = 2; length <= (2 * VectorKernels.MinimumLength) + 7; length++)
        {
            double[] upstream = [.. Enumerable.Range(0, length).Select(i => (double)((i * i) - 40))];
            double[] factor = [.. Enumerable.Range(0, length).Select(i => 7.0 - i)];
            var products = upstream.Zip(factor, (x, y) => x * y).Sum();
            Check(upstream.Sum(), target => VectorKernels.Accumulate(target, upstream));
            Check(-upstream.Sum(), target => VectorKernels.AccumulateNegated(target, upstream));
            Check(3 * upstream.Sum(), target => VectorKernels.AccumulateProduct(target, upstream, [3]));
            Check(products, target => VectorKernels.AccumulateProduct(target, upstream, factor));
            Check(-products, target => VectorKernels.AccumulateSumOfProducts(target, -1, upstream, factor));
            Assert.Equal(products, VectorKernels.SumOfProducts(upstream, factor));
        }

        static void Check(double expected, Action<double[]> add)
        {
            double[] target = [5];
            add(target);
            Assert.Equal(5 + expected, target[0]);
        }
    }

    // Next to 1e16 a one is lost to rounding. So the first element must meet the target before the one does.
    [Fact]
    public void AShortSumKeepsWhatIsLeftWhenTheTargetCancels()
    {
        foreach (var length in new[] { 2, 3, 8, VectorKernels.MinimumLength - 1 })
        {
            var upstream = new double[length];
            (upstream[0], upstream[^1]) = (-1e16, 1);
            double[] negated = [.. upstream.Select(value => -value)];
            Check(target => VectorKernels.Accumulate(target, upstream));
            Check(target => VectorKernels.AccumulateNegated(target, negated));
            Check(target => VectorKernels.AccumulateProduct(target, upstream, [1]));
            Check(target => VectorKernels.AccumulateProduct(target, negated, [.. Enumerable.Repeat(-1.0, length)]));
            Check(target => VectorKernels.AccumulateSumOfProducts(target, -1, negated, [.. Enumerable.Repeat(1.0, length)]));
        }

        static void Check(Action<double[]> add)
        {
            double[] target = [1e16];
            add(target);
            Assert.Equal(1, target[0]);
        }
    }

    // The first two elements overflow when added in order. Each of them cancels in its own lane, so the lanes would not see it.
    [Theory]
    [InlineData(VectorKernels.MinimumLength)]
    [InlineData(1000)]
    public void ALongSumRefusesAPartialSumThatOverflowsInOrder(int length)
    {
        var upstream = new double[length];
        (upstream[0], upstream[1], upstream[8], upstream[9]) = (1e308, 1e308, -1e308, -1e308);
        Check(target => VectorKernels.Accumulate(target, upstream));
        Check(target => VectorKernels.AccumulateNegated(target, upstream));
        Check(target => VectorKernels.AccumulateProduct(target, upstream, [0.9]));
        Check(target => VectorKernels.AccumulateProduct(target, upstream, [.. Enumerable.Repeat(0.9, length)]));

        static void Check(Action<double[]> add)
        {
            double[] target = [1];
            add(target);
            Assert.False(double.IsFinite(target[0]));
        }
    }

    // The elements cancel, but the product of each with the common factor overflows.
    [Theory]
    [InlineData(4)]
    [InlineData(40)]
    public void ASingleTargetSeesACommonFactorThatOverflows(int length)
    {
        double[] target = [0];
        VectorKernels.AccumulateProduct(target, [1e308, -1e308, .. new double[length - 2]], [2]);
        Assert.False(double.IsFinite(target[0]));
    }

    // Each half of the elements overflows when added alone, but the target cancels one of them.
    [Fact]
    public void ASingleTargetCanCancelASumThatOverflows()
    {
        foreach (var length in new[] { 2, 9, 40 })
        {
            var upstream = new double[length];
            upstream[0] = upstream[1] = 1e308;
            Check(target => VectorKernels.Accumulate(target, upstream), -1);
            Check(target => VectorKernels.AccumulateNegated(target, upstream), 1);
            Check(target => VectorKernels.AccumulateProduct(target, upstream, [1]), -1);
            Check(target => VectorKernels.AccumulateProduct(target, upstream, [.. Enumerable.Repeat(1.0, length)]), -1);
        }

        static void Check(Action<double[]> add, int sign)
        {
            double[] target = [sign * 1.5e308];
            add(target);
            Assert.Equal(-sign * 5e307, target[0], 1e293);
        }
    }

    [Fact]
    public void MultiplyByColumnsFusesEachTermInColumnOrderOnBothPaths()
    {
        var random = new Philox(5);
        foreach (var columns in new[] { 1, 2, 5 })
        {
            for (var rows = 1; rows <= (2 * VectorKernels.MinimumLength) + 7; rows++)
            {
                var matrix = Values(random, rows * columns);
                var vector = Values(random, columns);
                var actual = new double[rows];
                VectorKernels.MultiplyByColumns(matrix, rows, vector, actual);
                for (var i = 0; i < rows; i++)
                {
                    var expected = matrix[i] * vector[0];
                    for (var j = 1; j < columns; j++)
                    {
                        expected = Math.FusedMultiplyAdd(matrix[(j * rows) + i], vector[j], expected);
                    }

                    Assert.Equal(expected, actual[i]);
                }
            }
        }
    }

    // Spread exponents so that rounding, and a fused product, would be visible.
    private static double[] Values(Philox random, int length)
        => [.. Enumerable.Range(0, length).Select(_ => (random.NextDouble() - 0.3) * Math.Pow(2, random.NextInt32(-8, 9)))];
}
