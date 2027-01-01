// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Optimization;

public sealed class StochasticOptimizerTests
{
    [Fact]
    public void MomentumUsesTheCurrentRateAndClipsAcrossTrainableBlocks()
    {
        double[] start = [10, -7, -1, 3];
        ParameterBlock[] blocks = [new(1), new(2, Frozen: true), new(1)];
        var rule = Optimizers.Sgd(0.25, momentum: 0.5);
        var state = rule.Start<double>(start, blocks);
        Array.Clear(start);
        Array.Clear(blocks);
        double[] gradient = [3, double.MaxValue, -9, 4];
        Assert.Equal(5, state.Step(gradient, learningRate: 0.5, maxGradientNorm: 2.5));
        Assert.Equal([9.25, -7, -1, 2], state.Parameters.ToArray());
        Assert.Equal([3, double.MaxValue, -9, 4], gradient);
        // v = 0.5 [1.5, 2] + [0.25, -2]. The first rate override has expired.
        state.Step([0.25, 0, 0, -2]);
        Assert.Equal([9, -7, -1, 2.25], state.Parameters.ToArray());
        Assert.Equal(0.25, rule.LearningRate);
        Assert.Equal(2, state.StepCount);
    }

    [Fact]
    public void AdamCorrectsBothMomentsBeforeAddingEpsilon()
    {
        var state = Optimizers.Adam(0.5, beta1: 0.5, beta2: 0.25, epsilon: 1).Start<double>([1, 2]);
        Assert.Equal(2, state.Step([2, 0]));
        Assert.Equal(1 - 1.0 / 3, state.Parameters[0], 1e-15);
        Assert.Equal(2, state.Parameters[1]);
        state.Step([-1, 3]);
        // The opposite gradient cancels the first moment in slot zero.
        // Slot one has corrected mean 2 and second moment 9 / 1.25.
        Assert.Equal(1 - 1.0 / 3, state.Parameters[0], 1e-15);
        Assert.Equal(2 - 1 / (Math.Sqrt(9 / 1.25) + 1), state.Parameters[1], 1e-15);
    }

    [Fact]
    public void ZeroDecayDropsEarlierGradientsEvenAtExtremeScales()
    {
        var state = Optimizers.Adam(1, 0, 0, 1e-250).Start<double>([0, 0]);
        state.Step([1e250, -1e250]);
        Assert.Equal([-1.0, 1], state.Parameters.ToArray());
        state.Step([1e-250, -1e-250]);
        Assert.Equal([-1.5, 1.5], state.Parameters.ToArray());
        state.Step([0, 0]);
        Assert.Equal([-1.5, 1.5], state.Parameters.ToArray());
    }

    [Fact]
    public void AdamPreservesAnUpdateWhenTheUnscaledDirectionUnderflows()
    {
        var large = Math.ScaleB(1, 700);
        var tiny = 1 / large;
        var state = Optimizers.Adam(large, epsilon: large).Start<double>([0, 0]);
        // The rate cancels the denominator, but tiny / large alone rounds to zero.
        state.Step([tiny, -tiny]);
        Assert.Equal([-tiny, tiny], state.Parameters.ToArray());
    }

    [Fact]
    public void AdamCanRetryAnOverflowWithASmallerRate()
    {
        var large = Math.ScaleB(1, 700);
        var tiny = 1 / large;
        var state = Optimizers.Adam(tiny, beta1: 0.5, beta2: 0, epsilon: tiny).Start<double>([0]);
        state.Step([3 * large]);
        // The next mean is large and the RMS is zero. A unit rate overflows, but tiny cancels epsilon.
        Assert.Throws<OverflowException>(() => state.Step([0], learningRate: 1));
        Assert.Equal(1, state.StepCount);
        Assert.Equal(-tiny, state.Parameters[0]);
        state.Step([0]);
        Assert.Equal(-large, state.Parameters[0]);
        Assert.Equal(2, state.StepCount);
    }

    [Fact]
    public void AdamHandlesLargeGradientsAndADecayCloseToOne()
    {
        var decay = Math.BitDecrement(1);
        var state = Optimizers.Adam(1, decay, decay, double.MaxValue).Start<double>([0, 0]);
        for (var i = 1; i <= 40; i++)
        {
            state.Step([double.MaxValue, -double.MaxValue]);
            Assert.Equal(-i * 0.5, state.Parameters[0], 1e-13);
            Assert.Equal(i * 0.5, state.Parameters[1], 1e-13);
        }
    }

    [Fact]
    public void ClippingPreservesTheSmallestRepresentableComponent()
    {
        var large = Math.ScaleB(1, 1023);
        var small = Math.ScaleB(1, -52);
        double[] gradient = [large, small, -small, 0];
        // small / large is half a subnormal unit. After multiplying by 1.5 it rounds up to one unit.
        var sgd = Optimizers.Sgd(1).Start<double>([0, 0, 0, 0]);
        Assert.Equal(large, sgd.Step(gradient, maxGradientNorm: 1.5));
        Assert.Equal([-1.5, -double.Epsilon, double.Epsilon, 0], sgd.Parameters.ToArray());

        var adam = Optimizers.Adam(1, epsilon: double.Epsilon).Start<double>([0, 0, 0, 0]);
        adam.Step(gradient, maxGradientNorm: 1.5);
        Assert.Equal([-1.0, -0.5, 0.5, 0], adam.Parameters.ToArray());
    }

    [Fact]
    public void SubnormalClippingLimitRoundsEachCoordinateOnlyAfterScaling()
    {
        var state = Optimizers.Sgd(1).Start<double>([0, 0, 0]);
        var unit = double.Epsilon;
        // The exact clipped components in subnormal units are [3, 3, 2] / sqrt(22).
        state.Step([3 * unit, 3 * unit, 2 * unit], maxGradientNorm: unit);
        Assert.Equal([-unit, -unit, 0], state.Parameters.ToArray());
    }

    [Fact]
    public void AdamRetainsAZeroMeanAfterCancellation()
    {
        var state = Optimizers.Adam(1, beta1: 0.9, beta2: 0, epsilon: 1e-16).Start<double>([0]);
        state.Step([1]);
        // The new gradient cancels the previous one times beta1 exactly. A residual
        // from rounding the two normalized weights separately would be divided by epsilon.
        state.Step([-0.9]);
        state.Step([0]);
        Assert.Equal(-1, state.Parameters[0], 1e-15);
    }

    [Fact]
    public void AdamNormalizesAnOverflowingWeightedSum()
    {
        var state = Optimizers.Adam(1, beta1: 0.75, beta2: 0, epsilon: 1).Start<double>([0]);
        state.Step([double.MaxValue]);
        state.Step([double.MaxValue]);
        state.Step([-double.MaxValue / 8]);
        // In units of double.MaxValue the weighted sum is 21/16 - 1/8 = 19/16.
        // Dividing by 37/16 gives a finite mean of 19/37, and the RMS is 1/8.
        Assert.Equal(-2 - 152.0 / 37, state.Parameters[0], 2e-15);
    }

    [Fact]
    public void AdamCombinesOppositeGradientsBeforeRoundingTheMean()
    {
        var unit = double.Epsilon;
        var state = Optimizers.Adam(1, beta1: 0.375, beta2: 0, epsilon: unit).Start<double>([0, 0]);
        state.Step([unit, -unit]);
        state.Step([-unit, unit]);
        // The corrected means are ±5/11 of a subnormal unit, so both round to zero.
        // Rounding the inputs separately or the sum before division would undo the first step.
        Assert.Equal([-0.5, 0.5], state.Parameters.ToArray());
    }

    [Fact]
    public void AdamPreservesAConstantSubnormalRootMeanSquare()
    {
        var state = Optimizers.Adam(1, beta1: 0, beta2: 0.9, epsilon: double.Epsilon).Start<double>([0]);
        state.Step([2 * double.Epsilon]);
        state.Step([2 * double.Epsilon]);
        // Both the mean and RMS stay at two subnormal units. Each step subtracts 2 / 3.
        Assert.Equal(-4.0 / 3, state.Parameters[0], 1e-15);
    }

    [Fact]
    public void AdamRoundsTheCombinedRootMeanSquareForUnequalSubnormalGradients()
    {
        var state = Optimizers.Adam(1, beta1: 0, beta2: 0.9, epsilon: double.Epsilon).Start<double>([0]);
        state.Step([double.Epsilon]);
        state.Step([-2 * double.Epsilon]);
        // sqrt((0.9 + 4) / 1.9) rounds to two units, even though each weighted input rounds to one.
        Assert.Equal(-0.5 + 2.0 / 3, state.Parameters[0], 1e-15);
    }

    [Fact]
    public void NormClippingWorksBeyondTheRangeOfDouble()
    {
        var state = Optimizers.Sgd(1).Start<double>([0, 0]);
        var norm = state.Step([double.MaxValue, -double.MaxValue], maxGradientNorm: Math.Sqrt(2));
        Assert.Equal(double.PositiveInfinity, norm);
        Assert.Equal(-1, state.Parameters[0], 1e-15);
        Assert.Equal(1, state.Parameters[1], 1e-15);
        var tiny = Optimizers.Sgd(1).Start<double>([0]);
        tiny.Step([double.MaxValue], maxGradientNorm: 1e-250);
        Assert.Equal(-1e-250, tiny.Parameters[0]);
        var mixed = Optimizers.Sgd(1).Start<double>([0, 0]);
        mixed.Step([1e300, 1e-200], maxGradientNorm: 5e299);
        Assert.Equal(-5e-201, mixed.Parameters[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedStepCanBeRetriedWithoutChangingAnyHistory(bool adam)
    {
        var rule = adam ? Optimizers.Adam() : Optimizers.Sgd(0.01, 0.8);
        var state = rule.Start<float>([1, 2]);
        state.Step([1e-13f, 1]);
        var expected = state.Copy();
        Assert.Throws<ArgumentException>("gradient", () => state.Step([1, float.NaN]));
        Assert.Throws<ArgumentException>("gradient", () => state.Step([1, float.NegativeInfinity]));
        Assert.Throws<ArgumentException>("gradient", () => state.Step([1]));
        // The first proposed parameter is finite. Only the second exceeds float.MaxValue.
        Assert.Throws<OverflowException>(() => state.Step([2e-13f, 2], learningRate: 1e39));
        Assert.Equal(1, state.StepCount);
        Assert.Equal(expected.Parameters.ToArray(), state.Parameters.ToArray());
        for (var i = 0; i < 3; i++)
        {
            state.Step([1e-10f, -1]);
            expected.Step([1e-10f, -1]);
            Assert.Equal(expected.Parameters.ToArray(), state.Parameters.ToArray());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SeededMiniBatchesResumeExactlyFromACopy(bool adam)
    {
        var rule = adam ? Optimizers.Adam(0.03) : Optimizers.Sgd(0.08, 0.5);
        var fitted = rule.Start<double>([0, 0, 4], [new(2), new(1, Frozen: true)]);
        for (var i = 0; i < 41; i++)
        {
            Train(fitted);
        }

        var saved = fitted.Copy();
        for (var i = 0; i < 959; i++)
        {
            Train(fitted);
        }

        Assert.Equal(41, saved.StepCount);
        var resumed = saved.Copy();
        while (resumed.StepCount < fitted.StepCount)
        {
            Train(resumed);
        }

        Assert.Equal(1000, resumed.StepCount);
        Assert.Equal(fitted.Parameters.ToArray(), resumed.Parameters.ToArray());
        Assert.Equal(2, resumed.Parameters[0], 1e-5);
        Assert.Equal(-1, resumed.Parameters[1], 1e-5);
        Assert.Equal(4, resumed.Parameters[2]);
        Assert.Equal(41, saved.StepCount);

        static void Train(OptimizerState<double> state)
        {
            var rng = new Philox(547, checked((uint)state.StepCount));
            var p = state.Parameters;
            Span<double> gradient = stackalloc double[3];
            gradient.Clear();
            for (var j = 0; j < 8; j++)
            {
                var x = rng.NextDouble() * 2 - 1;
                var residual = p[0] + p[1] * x - (2 - x);
                gradient[0] += residual / 8;
                gradient[1] += residual * x / 8;
            }

            state.Step(gradient, maxGradientNorm: 1);
        }
    }

    [Fact]
    public void StatesAreIndependentAndCanConsumeTheirOwnParameterView()
    {
        var rule = Optimizers.Sgd(0.5);
        var first = rule.Start<double>([1, 2]);
        var second = rule.Start<double>([1, 2]);
        first.Step(first.Parameters);
        first.Step(first.Parameters);
        Assert.Equal([0.25, 0.5], first.Parameters.ToArray());
        Assert.Equal([1.0, 2], second.Parameters.ToArray());
        Assert.Equal(0, second.StepCount);
    }

    [Fact]
    public void WarmStepsReuseAllBuffers()
    {
        foreach (var rule in new[] { Optimizers.Sgd(0.01), Optimizers.Sgd(0.01, 0.9), Optimizers.Adam() })
        {
            var state = rule.Start<double>([1, 2, 3], [new(2), new(1, Frozen: true)]);
            double[] gradient = [3, -4, 9];
            state.Step(gradient, maxGradientNorm: 1);
            var before = AllocationCounter.Start();
            for (var i = 0; i < 100; i++)
            {
                state.Step(gradient, maxGradientNorm: 1);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
            Assert.Equal(101, state.StepCount);
        }
    }

    [Fact]
    public void NonrepresentableVelocityLeavesThePreviousStepIntact()
    {
        var state = Optimizers.Sgd(0.25, 0.5).Start<double>([0, 0]);
        state.Step([1, double.MaxValue]);
        var saved = state.Copy();
        Assert.Throws<OverflowException>(() => state.Step([10, double.MaxValue]));
        state.Step([0, 0]);
        saved.Step([0, 0]);
        Assert.Equal(saved.Parameters.ToArray(), state.Parameters.ToArray());
        Assert.Equal(2, state.StepCount);
    }

    [Fact]
    public void SupportAgreesWithStartForEachRule()
    {
        Check<float>(supported: true);
        Check<double>(supported: true);
        Check<Half>(supported: false);

        static void Check<T>(bool supported) where T : struct, IFloatingPointIeee754<T>
        {
            Assert.Equal(supported, StochasticOptimizer.IsSupported<T>());
            foreach (var rule in new[] { Optimizers.Sgd(1), Optimizers.Adam() })
            {
                if (supported)
                {
                    Assert.Equal([T.One], rule.Start<T>([T.One]).Parameters.ToArray());
                }
                else
                {
                    Assert.Throws<NotSupportedException>(() => rule.Start<T>([T.One]));
                }
            }
        }
    }

    // The guide to optimization has this method. If it changes here, change it there too.
    [Fact]
    public void AGenericCallerChoosesAPrecisionBeforeItAllocates()
    {
        Assert.Equal([0.5, -1.5], Step<Half>([1, -3]));
        // Half of 0.1 is exact in binary, so each result shows the precision that held the target.
        Assert.Equal([0.05], Step<double>([0.1]));
        Assert.Equal([0.05f], Step<float>([0.1]));
        Assert.Equal([0.05], Step<Half>([0.1]));

        static double[] Step<T>(double[] targets) where T : struct, IFloatingPointIeee754<T>
        {
            if (!Losses.IsSupported<T>() || !StochasticOptimizer.IsSupported<T>())
            {
                return Step<double>(targets);
            }

            var values = Array.ConvertAll(targets, T.CreateChecked);
            var gradient = new T[values.Length];
            var state = Optimizers.Sgd(0.5).Start<T>(new T[values.Length]);
            Losses.HalfSquaredError(state.Parameters, values, gradient, LossReduction.Sum);
            state.Step(gradient);
            return Array.ConvertAll(state.Parameters.ToArray(), double.CreateChecked);
        }
    }

    [Fact]
    public void InvalidParametersAndPartitionsAreRejected()
    {
        var rule = Optimizers.Sgd(1);
        Assert.Throws<NotSupportedException>(() => rule.Start<Half>([Half.One]));
        Assert.Throws<ArgumentException>("initial", () => rule.Start<double>([]));
        Assert.Throws<ArgumentException>("initial", () => rule.Start<double>([1, double.NaN]));
        Assert.Throws<ArgumentException>("initial", () => rule.Start<float>([float.PositiveInfinity]));
        Assert.Throws<ArgumentException>("blocks", () => rule.Start<double>([1, 2], [new(1)]));
        Assert.Throws<ArgumentException>("blocks", () => rule.Start<double>([1], [new(1), new(1)]));
        Assert.Throws<ArgumentException>("blocks", () => rule.Start<double>([1, 2], [new(1), new(int.MaxValue)]));
        Assert.Throws<ArgumentException>("blocks", () => rule.Start<double>([1, 2], [new(0), new(2)]));
        Assert.Throws<ArgumentException>("blocks", () => rule.Start<double>([1, 2], [new(2, Frozen: true)]));
        var state = rule.Start<double>([1, 2], [new(1), new(1, Frozen: true)]);
        Assert.Throws<ArgumentException>("gradient", () => state.Step([1, double.NaN]));
        Assert.Equal(0, state.StepCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RatesEpsilonAndClippingMustBePositiveAndFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("learningRate", () => Optimizers.Sgd(value));
        Assert.Throws<ArgumentOutOfRangeException>("learningRate", () => Optimizers.Adam(value));
        Assert.Throws<ArgumentOutOfRangeException>("epsilon", () => Optimizers.Adam(epsilon: value));
        var state = Optimizers.Adam().Start<double>([1]);
        Assert.Throws<ArgumentOutOfRangeException>("learningRate", () => state.Step([1], learningRate: value));
        Assert.Throws<ArgumentOutOfRangeException>("maxGradientNorm", () => state.Step([1], maxGradientNorm: value));
        Assert.Equal(0, state.StepCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void DecaysMustBeInTheHalfOpenUnitInterval(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("momentum", () => Optimizers.Sgd(1, value));
        Assert.Throws<ArgumentOutOfRangeException>("beta1", () => Optimizers.Adam(beta1: value));
        Assert.Throws<ArgumentOutOfRangeException>("beta2", () => Optimizers.Adam(beta2: value));
    }
}
