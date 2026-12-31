// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class ProductKernelTests
{
    private const double Ln2 = 0.693147180559945309;
    private static readonly string[] s_names = ["east", "north", "day"];
    private static readonly string[] s_space = ["east", "north"];
    private static readonly string[] s_time = ["day"];

    // Every site at every time. The covariance is then the Kronecker product of a matrix in space and one in time.
    [Fact]
    public void ACompleteGridGivesAKroneckerProduct()
    {
        double[][] sites = [[0, 0], [3, 4], [-1, 2]];
        double[] times = [0, 0.5, 2, 7];
        var values = sites.SelectMany(site => times.SelectMany(time => (double[])[.. site, time])).ToArray();
        var kernel = Kernels.Exponential(2, 5).OnColumns([0, 1]) * Kernels.SquaredExponential(1.5, 3).OnColumns([2]);
        var actual = Symmetric(kernel, values, 3);
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < 12; j++)
            {
                var (a, b) = (sites[i / 4], sites[j / 4]);
                var distance = Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]));
                var lag = (times[i % 4] - times[j % 4]) / 3;
                var expected = 2 * Math.Exp(-distance / 5) * (1.5 * Math.Exp(-0.5 * lag * lag));
                Assert.Equal(expected, actual[i * 12 + j], 1e-15);
                Assert.Equal(actual[j * 12 + i], actual[i * 12 + j]);
            }
        }

        // The same features in another column order.
        double[] moved = [.. values.Chunk(3).SelectMany(row => (double[])[row[2], row[0], row[1]])];
        Assert.Equal(actual, Symmetric(Kernels.Exponential(2, 5).OnColumns([1, 2])
            * Kernels.SquaredExponential(1.5, 3).OnColumns([0]), moved, 3));
    }

    [Fact]
    public void EveryMatrixMethodAgreesWithSinglePairs()
    {
        // More rows than one block, with a gap between rows and between columns.
        const int Rows = 300;
        var random = new Philox(820);
        var buffer = Enumerable.Range(0, Rows * 10).Select(_ => 40 * random.NextDouble() - 20).ToArray();
        var features = new ReadOnlyTensorSpan<double>(buffer, 0, [Rows, 4], [10, 2]);
        var space = Kernels.SquaredExponential(3, 0.4).OnColumns([3, 1]);
        var time = Kernels.Exponential(0.5, 0.02).OnColumns([0]);
        var trend = (Kernels.Linear(0.1) + Kernels.Constant(1)).OnColumns([2]);
        foreach (var kernel in new[] { space * time, space * trend, space * time * trend + space, space + trend * time })
        {
            var symmetric = new double[Rows * Rows];
            var cross = new double[Rows * Rows];
            var diagonal = new double[Rows];
            kernel.Symmetric(features, symmetric);
            kernel.Cross(features, features, cross);
            kernel.Diagonal(features, diagonal);
            Assert.Equal(symmetric, cross);
            for (var i = 0; i < Rows; i++)
            {
                Assert.Equal(diagonal[i], symmetric[i * Rows + i]);
                for (var j = 0; j <= i; j += 7)
                {
                    var pair = kernel.Evaluate(features, i, features, j);
                    Assert.Equal(pair, symmetric[i * Rows + j]);
                    var exact = kernel.ExactCovariance(features, i, features, j).GetSum();
                    Assert.True(Math.Abs(pair - exact) <= 1e-11 * Math.Abs(exact) + double.Epsilon, $"{pair} {exact}");
                }
            }
        }
    }

    [Fact]
    public void GroupingDoesNotAffectAProduct()
    {
        double[] values = [0.3, -2, 1.7, 5, 0.1, 9];
        var (a, b, c) = (Kernels.Exponential(1.1, 3), Kernels.Linear(0.7) + Kernels.Constant(0.3),
            Kernels.SquaredExponential(1.3, 4));
        var expected = Symmetric(a * b * c, values, 2);
        Assert.Equal(expected, Symmetric(a * (b * c), values, 2));
        Assert.Equal(expected, Symmetric(a.Multiply(b).Multiply(c), values, 2));
        Assert.Equal(expected, Symmetric(Kernels.Product(Kernels.Product(a, b), c), values, 2));
    }

    // Two factors of e^-600 are far below the range of a double together. A large factor can lift them back.
    [Theory]
    [InlineData(400, 1)]
    [InlineData(600, 1e150)]
    [InlineData(600, 1e130)]
    [InlineData(600, -1e150)]
    public void AFactorCanLiftASmallProduct(double distance, double feature)
    {
        var decay = Kernels.Exponential(1, 1);
        var kernel = decay.OnColumns([0]) * decay.OnColumns([1]) * Kernels.Linear(1).OnColumns([2]);
        double[] x = [0, 0, Math.Abs(feature)];
        double[] y = [distance, distance, feature];
        var logarithm = 2 * Math.Log(Math.Abs(feature)) - 2 * distance;
        var expected = Math.Sign(feature) * Math.Exp(logarithm);
        var actual = kernel.Evaluate(x, y);
        Assert.True(Math.Abs(actual - expected) <= 1e-12 * Math.Abs(expected), $"{actual} {expected}");
        Assert.Equal(kernel.ExactCovariance(x, y).GetSum(), actual, 1e-12 * Math.Abs(expected));

        // The other units keep what a double loses.
        var scaled = kernel.EvaluateScaled(x, y);
        Assert.Equal(1, scaled / (Math.Sign(feature) * Math.Exp(logarithm + 512 * Ln2)), 1e-12);
        Assert.False(kernel.IsZero(x, y));
        var row = new double[1];
        kernel.Cross(new ReadOnlyTensorSpan<double>(x, [1, 3]), new ReadOnlyTensorSpan<double>(y, [1, 3]), row);
        Assert.Equal(actual, row[0]);
    }

    [Fact]
    public void ALinearFactorCanLiftADistantCovarianceAboveTheCutoff()
    {
        var large = Math.ScaleB(1, 1000);
        var distance = Kernels.Exponential(1, 1).OnColumns([0]);
        var linear = Kernels.Linear(large).OnColumns([1]);
        double[] x = [0, large];
        double[] y = [2300, large];
        // The linear factor is 2^3000. Rounding its logarithm can change the answer by a few parts in 10^13.
        var expected = Math.Exp(3000 * Ln2 - 2300);
        var result = new double[1];
        foreach (var kernel in new[] { distance * linear, linear * distance, (distance + Kernels.Constant(0)) * linear })
        {
            kernel.Cross(new(x, [1, 2]), new(y, [1, 2]), result);
            Assert.Equal(1, result[0] / expected, 1e-12);
            Assert.Equal(1, Math.ScaleB(kernel.EvaluateScaled(x, y), -512) / expected, 1e-12);
            Assert.False(kernel.IsZero(x, y));
        }
    }

    [Fact]
    public void ProductsUseUnroundedFactorsAtTheOverflowBoundary()
    {
        // The second factor rounds to one. Its contribution exceeds half the gap from MaxValue to 2^1024.
        var kernel = Kernels.Constant(double.MaxValue) * (Kernels.Constant(1) + Kernels.Constant(Math.ScaleB(1, -53)));
        Assert.Throws<OverflowException>(() => Symmetric(kernel, [1], 1));
        Assert.Throws<OverflowException>(() => kernel.Diagonal(new([1], [1, 1]), new double[1]));
    }

    [Fact]
    public void ProductsUseUnroundedFactorsAtTheSmallestMidpoint()
    {
        var aboveHalf = Kernels.Constant(0.5) + Kernels.Constant(Math.ScaleB(1, -55));
        var kernel = Kernels.Constant(double.Epsilon) * aboveHalf;
        Assert.Equal(double.Epsilon, Symmetric(kernel, [1], 1)[0]);
        Assert.Equal(double.Epsilon, Symmetric(kernel + Kernels.Constant(0), [1], 1)[0]);
    }

    [Fact]
    public void AnIntermediateUnderflowCannotLowerTheProductBound()
    {
        var small = Kernels.Constant(1e-300);
        var large = Kernels.Constant(1e300);
        var product = small * small * large * large;
        Assert.True(product.Maximum >= product.Evaluate([1], [1]));
        Assert.Equal(0, (Kernels.Constant(0) * Kernels.Linear(1)).Maximum);
    }

    [Fact]
    public void FactorsOutsideTheRangeCanGiveAProductInsideIt()
    {
        // 1e400 × 1e-200 × e^-1. The first factor overflows alone.
        var kernel = Kernels.Linear(1).OnColumns([0]) * Kernels.Exponential(1e-200, 2).OnColumns([1]);
        Assert.Equal(1, kernel.Evaluate([1e200, 0], [1e200, 2]) / (1e200 * Math.Exp(-1)), 1e-14);
        Assert.Throws<OverflowException>(() => Symmetric(Kernels.Linear(1) * Kernels.Constant(1e10), [1e150], 1));
        var tiny = Kernels.Constant(1e-300) * Kernels.Constant(1e-300);
        Assert.Equal(0, tiny.Evaluate([1], [1]));
        Assert.Equal(1, (tiny * Kernels.Constant(1e300) * Kernels.Constant(1e300)).Evaluate([1], [1]), 1e-15);
        Assert.Equal(0, Symmetric(Kernels.Constant(0) * Kernels.Linear(1), [5], 1)[0]);

        // Both factors have the same decay, so their product must have the decay of twice the distance at any distance.
        var half = Kernels.SquaredExponential(1, 1);
        foreach (var distance in new[] { 0, 1e-9, 1, 20, 37, 38.5, 45, 53, 60 })
        {
            var (significand, exponent) = (half * half).EvaluateWide([0], [distance]);
            Assert.Equal(-distance * distance, Math.Log(significand) + exponent * Ln2, 1e-12 * (1 + distance * distance));
        }
    }

    // A linear factor makes a product negative, so a sum can cancel in a term that is not affine.
    [Fact]
    public void ASumDetectsCancellationInAProduct()
    {
        var product = Kernels.Linear(1).OnColumns([0]) * Kernels.SquaredExponential(1, 1).OnColumns([1]);
        double[] x = [1, 0];
        double[] y = [-1, 0.7];
        var magnitude = -product.Evaluate(x, y);
        Assert.InRange(magnitude, 0.7, 0.8);
        foreach (var kernel in new[]
        {
            product + Kernels.Constant(magnitude), product + Kernels.Constant(magnitude) * Kernels.Constant(1),
            (product + Kernels.Constant(magnitude)) * Kernels.Constant(3),
        })
        {
            // What is left is only the rounding error of the constant, and needs exact arithmetic.
            var expected = kernel.ExactCovariance(x, y).GetSum();
            Assert.InRange(Math.Abs(expected), 1e-20, 1e-15);
            Assert.Equal(1, kernel.Evaluate(x, y) / expected, 1e-13);
            Assert.True(kernel.CanBeNegative);
            Assert.True(kernel.MaximumCancelable > 0);
            Assert.True(kernel.Cancelable(x, y) >= 0.99 * magnitude);
            Assert.True(kernel.Cancels(x, y, Math.ScaleB(expected, CompensatedSum.ScaledPower)));
        }

        // Without a negative term nothing can cancel.
        var positive = Kernels.Exponential(1, 1) * Kernels.Exponential(2, 1) + Kernels.Constant(1);
        Assert.False(positive.CanBeNegative);
        Assert.Equal(0, positive.MaximumCancelable);
        Assert.Equal(3, positive.Maximum);
        Assert.False(positive.Cancels(x, y, Math.ScaleB(positive.Evaluate(x, y), CompensatedSum.ScaledPower)));
        Assert.Equal(0, product.Cancelable(x, y));
        Assert.Equal(double.PositiveInfinity, product.Maximum);
    }

    [Fact]
    public void TheVarianceIsAProductToo()
    {
        var kernel = Kernels.Exponential(1.1, 3).OnColumns([1]) * (Kernels.Constant(0.3) + Kernels.SquaredExponential(2, 1));
        Assert.True(kernel.TryGetVariance(out var variance));
        Assert.Equal(1.1 * 2.3, variance.GetSum(), 1e-15);
        Assert.False((kernel * Kernels.Linear(1)).TryGetVariance(out _));
        Assert.False(kernel.TryGetAffineParameters(out _, out _));
    }

    [Fact]
    public void SelectionsCanBeNested()
    {
        double[] values = [1, 2, 3, 4, -1, 0.5, 2.5, 7];
        var plain = Kernels.Exponential(1, 2);
        var expected = Symmetric(plain.OnColumns([2]) + Kernels.Linear(1).OnColumns([3]), values, 4);
        var inner = plain.OnColumns([1]) + Kernels.Linear(1).OnColumns([0]);
        Assert.Equal(expected, Symmetric(inner.OnColumns([3, 2]), values, 4));
        Assert.Equal(expected, Symmetric(inner.OnColumns([1, 2, 0]).OnColumns([1, 3, 2]), values, 4));

        // More columns than the stack holds.
        var many = Enumerable.Range(0, 80).Select(k => (double)k).ToArray();
        int[] reversed = [.. Enumerable.Range(0, 40).Reverse()];
        Assert.Equal(Symmetric(plain, many, 40), Symmetric(plain.OnColumns(reversed), many, 40));
        Assert.Equal(40, plain.OnColumns(reversed).ExactCovariance(many.AsSpan(..40), many.AsSpan(..40)).GetSum() * 40);
    }

    [Fact]
    public void ComposingColumnPositionsKeepsTheOuterRequirements()
    {
        var first = Kernels.Linear(1).OnColumns([0]);
        var nested = first.OnColumns([1, 5]);
        Assert.Throws<ArgumentException>("features", () => Symmetric(nested, [1, 2], 2));
        Assert.Equal(4, Symmetric(nested, [1, 2, 3, 4, 5, 6], 6)[0]);
        var named = first.OnColumns(s_space, s_names);
        Assert.Equal(s_names, named.FeatureNames);
        Assert.Equal(9, Symmetric(named, [3, 4, 5], 3)[0]);
    }

    [Fact]
    public void AnExactZeroNeedsNoExpansionOfTheOtherFactor()
    {
        var kernel = Kernels.Exponential(2, 1).OnColumns([0]) * Kernels.Linear(1).OnColumns([1]);
        double[] x = [0, 0];
        double[] y = [1, 1];
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Cross(new(x, [1, 2]), new(y, [1, 2]), result);
            return result;
        });

        Assert.Equal(0, result[0]);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void AColdProductDoesNotCopyEveryPrefix()
    {
        var unit = Kernels.Constant(1);
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            var product = unit;
            for (var i = 1; i < 1024; i++)
            {
                product *= unit;
            }

            product.Cross(new([0], [1, 1]), new([1], [1, 1]), result);
            return product;
        });

        Assert.Equal(1, result[0]);
        // The expression and one array of references fit within 80 bytes per factor.
        Assert.InRange(bytes, 0, 80 * 1024);
    }

    [Fact]
    public void FlatteningPreservesOrderWhenTheOperandsContainOtherOperations()
    {
        var x = new double[] { 0 };
        var y = new double[] { 1 };
        var affine = Kernels.Constant(1) + Kernels.Linear(2);
        var term = Kernels.Exponential(1, 2);
        var factor = term + affine;
        var left = factor;
        var right = term;
        for (var i = 1; i < 128; i++)
        {
            var next = i % 2 == 0 ? factor : term;
            left *= next;
            right = (i % 2 == 0 ? term : factor) * right;
        }

        // Each pair contributes exp(-1/2) (1 + exp(-1/2)).
        var expected = Math.Pow(Math.Exp(-0.5) * (1 + Math.Exp(-0.5)), 64);
        Assert.Equal(expected, left.Evaluate(x, y), expected * 1e-13);
        Assert.Equal(left.Evaluate(x, y), right.Evaluate(x, y));
    }

    [Fact]
    public void WideColumnSelectionsReuseScratchSpaceForEveryPair()
    {
        var wide = Kernels.Linear(1).OnColumns([.. Enumerable.Range(0, 17).Reverse()]) + Kernels.Constant(1);
        var values = Enumerable.Repeat(1.0, 34).ToArray();
        var result = new double[4];
        var bytes = AllocationCounter.Allocated(() =>
        {
            wide.Symmetric(new(values, [2, 17]), result);
            return result;
        });

        Assert.All(result, value => Assert.Equal(18, value));
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void CancellationDoesNotRepeatEveryInnerSum()
    {
        // At (1, -1) the offset and slope cancel. Retrying every sum twice would visit
        // the innermost sum at least 512 times, allocating several MB for one covariance.
        var offset = Kernels.Constant(1).OnColumns([0]);
        var slope = Kernels.Linear(1);
        var kernel = offset + slope;
        for (var i = 1; i < 10; i++)
        {
            kernel = kernel * Kernels.Constant(2) + offset + slope;
        }

        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
            return result;
        });

        Assert.Equal(0, result[0]);
        Assert.InRange(bytes, 0, 512 * 1024);
    }

    [Fact]
    public void SharedSumsAndProductsCanRepresentMoreTermsThanFitInAnArray()
    {
        var sum = Kernels.Exponential(1, 1);
        var product = sum;
        for (var i = 0; i < 40; i++)
        {
            sum += sum;
            product *= product;
        }

        var count = Math.ScaleB(1, 40);
        Assert.Equal<double[]>([count, count / Math.E, count / Math.E, count], Symmetric(sum, [0, 1], 1));
        Assert.Equal<double[]>([1, 0, 0, 1], Symmetric(product, [0, 1], 1));
        Assert.True(sum.TryGetVariance(out var variance));
        Assert.Equal(count, variance.GetSum());
        Assert.True(product.TryGetVariance(out variance));
        Assert.Equal(1, variance.GetSum());
    }

    [Fact]
    public void AlternatingKernelsUseAnExplicitStack()
    {
        var unit = Kernels.Constant(1);
        var kernel = Kernels.Exponential(1, 1);
        for (var i = 0; i < 10_000; i++)
        {
            kernel = (kernel + unit) * unit;
        }

        Assert.Equal(10_001, Symmetric(kernel, [1], 1)[0]);
        Assert.Equal(10_001, kernel.ExactCovariance([1], [1]).GetSum());
        Assert.True(kernel.TryGetVariance(out var variance));
        Assert.Equal(10_001, variance.GetSum());
        Assert.Equal(10_001, kernel.Maximum);
        Assert.Equal(0, kernel.MaximumCancelable);
        Assert.False(kernel.CanBeNegative);
        Assert.False(kernel.IsZero([1], [1]));
        Assert.Equal(10_001, kernel.OnColumns([1]).Evaluate([0, 1], [0, 1]));
    }

    [Fact]
    public void ADeepProductCanBoundAnUnboundedSumWithoutReevaluatingIt()
    {
        var kernel = Kernels.Exponential(1, 1);
        var linear = Kernels.Linear(1).OnColumns([0]);
        for (var i = 0; i < 31; i++)
        {
            kernel = (kernel + linear) * Kernels.Constant(1);
        }

        // The linear terms vanish for these rows. Only the exponential tail remains.
        Assert.Equal(1, kernel.EvaluateScaled([0], [800]) / Math.Exp(512 * Ln2 - 800), 1e-12);
    }

    [Fact]
    public void NestedProductsPreserveTheScaledTail()
    {
        var kernel = Kernels.Exponential(1, 1);
        for (var i = 0; i < 8; i++)
        {
            kernel = (kernel + Kernels.Constant(0)) * Kernels.Constant(1);
        }

        // exp(−800) is below double precision but 2^512 exp(−800) is normal.
        Assert.Equal(0, kernel.Evaluate([0], [800]));
        Assert.Equal(1, kernel.EvaluateScaled([0], [800]) / Math.Exp(512 * Ln2 - 800), 1e-12);
        Assert.Equal(0, kernel.EvaluateScaled([0], [1e4]));
    }

    [Fact]
    public void NamesGiveTheRequestedOrder()
    {
        double[] values = [0, 0, 1, 3, 4, 2];
        var space = Kernels.Exponential(2, 5);
        var time = Kernels.Exponential(1, 3);
        var byName = space.OnColumns(s_space, s_names) * time.OnColumns(s_time, s_names);
        var byPosition = space.OnColumns([0, 1]) * time.OnColumns([2]);
        Assert.Equal(s_names, byName.FeatureNames);
        Assert.Equal(s_names, (byName * byName).FeatureNames);
        Assert.Equal(s_names, (byName + Kernels.Constant(1)).FeatureNames);
        Assert.Empty(byPosition.FeatureNames);
        Assert.Empty(space.FeatureNames);
        Assert.Equal(Symmetric(byPosition, values, 3), Symmetric(byName, values, 3));

        // The same names find the same features after the columns have moved.
        string[] moved = ["day", "east", "north"];
        var other = space.OnColumns(s_space, moved) * time.OnColumns(s_time, moved);
        Assert.Equal(moved, other.FeatureNames);
        Assert.Equal(Symmetric(byName, values, 3), Symmetric(other, [1, 0, 0, 2, 3, 4], 3));

        // Kernels made for different matrices do not combine.
        var error = Assert.Throws<ArgumentException>("right", () => byName + other);
        Assert.Contains("east, north, day", error.Message, StringComparison.Ordinal);
        Assert.Contains("day, east, north", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("right", () => byName * other);
        Assert.Throws<ArgumentException>("right", () => byName * time.OnColumns([3]));
        Assert.Throws<ArgumentException>("right", () => time.OnColumns([3]) + byName);
        Assert.Throws<ArgumentException>("right", () => (time.OnColumns([3]) * time) + byName);

        // A named kernel needs a matrix with all of its features.
        Assert.Throws<ArgumentException>("features", () => Symmetric(byName, values[..4], 2));
        Assert.Throws<ArgumentException>("features", () => Symmetric(byName, [.. values, 1, 1], 4));
        Assert.Equal(["day", "noise", "east", "north"],
            other.OnColumns(moved, ["day", "noise", "east", "north"]).FeatureNames);
        Assert.Throws<ArgumentException>("columns", () => other.OnColumns(s_names, s_names));
        Assert.Throws<ArgumentException>("columns", () => other.OnColumns(s_space, s_names));
        Assert.Throws<ArgumentException>("columns", () => other.OnColumns([0, 1]));
    }

    [Fact]
    public void FeatureErrorsLimitAndEscapeNamesWithoutChangingThem()
    {
        string[] names = ["east\nwest", "day\u202e", new string('a', 100), "d", "e", "f", "g", "h", "unlisted"];
        var linear = Kernels.Linear(1);
        var named = linear.OnColumns([names[0]], names);
        Assert.Equal(names, named.FeatureNames);

        var missing = Assert.Throws<ArgumentException>("columns", () => linear.OnColumns(["x\ry"], names));
        Assert.Contains(@"x\u000dy", missing.Message, StringComparison.Ordinal);
        Assert.Contains(@"east\u000awest", missing.Message, StringComparison.Ordinal);
        Assert.Contains(@"day\u202e", missing.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(names[2], missing.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(names[^1], missing.Message, StringComparison.Ordinal);

        var duplicate = Assert.Throws<ArgumentException>("columns", () => linear.OnColumns([names[0], names[0]], names));
        var mismatch = Assert.Throws<ArgumentException>("right", () => named + linear.OnColumns(s_time, s_names));
        var width = Assert.Throws<ArgumentException>("features", () => Symmetric(named, [1], 1));
        Assert.All([duplicate, mismatch, width], error =>
            Assert.Contains(@"east\u000awest", error.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void ACallerCannotChangeTheNamesUsedToCombineKernels()
    {
        var names = s_names.ToArray();
        var kernel = Kernels.Linear(1).OnColumns(s_space, names);
        names[0] = "west";

        Assert.Equal(s_names, kernel.FeatureNames);
        Assert.Throws<NotSupportedException>(() => ((System.Collections.ICollection)kernel.FeatureNames).SyncRoot);
        Assert.Throws<ArgumentException>("right", () => kernel + Kernels.Linear(1).OnColumns(s_time, names));
    }

    [Fact]
    public void AColumnPositionMustLeaveRoomForTheColumnCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>("columns", () => Kernels.Linear(1).OnColumns([int.MaxValue]));
    }

    [Fact]
    public void InvalidColumnsAreRejected()
    {
        var kernel = Kernels.Exponential(1, 1);
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns([]));
        Assert.Throws<ArgumentOutOfRangeException>("columns", () => kernel.OnColumns([0, -1]));
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns([1, 0, 1]));
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns([2]).OnColumns([0, 1]));

        var unknown = Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns(["Day"], s_names));
        Assert.Contains("no feature 'Day'. The features are east, north, day.", unknown.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns([], s_names));
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns(["day", "day"], s_names));
        Assert.Throws<ArgumentException>("columns", () => kernel.OnColumns([null!], s_names));
        Assert.Throws<ArgumentException>("featureNames", () => kernel.OnColumns(s_time, []));
        Assert.Throws<ArgumentException>("featureNames", () => kernel.OnColumns(s_time, ["day", "day"]));
        Assert.Throws<ArgumentException>("featureNames", () => kernel.OnColumns(s_time, ["day", null!]));

        // The matrix methods reject a matrix that is too narrow.
        var third = kernel.OnColumns([2]);
        double[] values = [1, 2, 3, 4];
        var error = Assert.Throws<ArgumentException>("features", () => Symmetric(third, values, 2));
        Assert.Contains("uses column 2, counted from zero, but there are 2 columns", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("features", () => Symmetric(third * kernel + kernel, values, 2));
        Assert.Throws<ArgumentException>("features",
            () => third.Diagonal(new ReadOnlyTensorSpan<double>(values, [2, 2]), new double[2]));
        Assert.Throws<ArgumentException>("x", () => third.Cross(new ReadOnlyTensorSpan<double>(values, [2, 2]),
            new ReadOnlyTensorSpan<double>(values, [2, 2]), new double[4]));

        // A column that no kernel reads must still be finite.
        Assert.Throws<ArgumentException>("features", () => Symmetric(kernel.OnColumns([0]), [1, double.NaN], 2));
        Assert.Throws<ArgumentNullException>("right", () => kernel * null!);
        Assert.Throws<ArgumentNullException>("left", () => null! * kernel);
        Assert.Throws<ArgumentNullException>("other", () => kernel.Multiply(null!));
    }

    private static double[] Symmetric(Kernel kernel, double[] values, int columns)
    {
        var rows = values.Length / columns;
        var result = new double[rows * rows];
        kernel.Symmetric(new ReadOnlyTensorSpan<double>(values, [rows, columns]), result);
        return result;
    }
}
