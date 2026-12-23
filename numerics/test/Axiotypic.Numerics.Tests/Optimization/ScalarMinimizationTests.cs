// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class ScalarMinimizationTests
{
    [Fact]
    public void QuadraticUsesInterpolationAndEnclosesTheMinimum()
    {
        var result = ScalarMinimization.Brent(x => (x - 2) * (x - 2), -8, 10);
        Assert.True(result.Converged);
        Assert.InRange(2, result.LowerBound, result.UpperBound);
        Assert.Equal(2, result.X, 3e-12);
        Assert.InRange(result.UpperBound - result.LowerBound, 0, 6.01e-12);
        // Pure golden-section search would take more than 50 iterations for this bracket.
        Assert.InRange(result.Evaluations, 3, 10);
    }

    [Theory]
    [InlineData(1, -5)]
    [InlineData(-1, 13)]
    public void MonotoneFunctionsRetainTheExactEndpoint(double slope, double expected)
    {
        var result = ScalarMinimization.Brent(x => slope * x, -5, 13);
        Assert.True(result.Converged);
        Assert.Equal(expected, result.X);
        Assert.Equal(slope * expected, result.Value);
        Assert.InRange(result.X, result.LowerBound, result.UpperBound);
    }

    [Fact]
    public void ConstantFunctionDoesNotRequireAPerfectParabolicFit()
    {
        var result = ScalarMinimization.Brent(_ => 0.5, -2, 8);
        Assert.True(result.Converged);
        Assert.InRange(result.X, -2, 8);
        Assert.Equal(0.5, result.Value);
    }

    [Fact]
    public void CuspRemainsInsideTheBracketAndEveryPointIsEvaluatedOnce()
    {
        var points = new HashSet<double>();
        var options = new ScalarSolverOptions { AbsoluteTolerance = 1e-8, RelativeTolerance = 0 };
        var result = ScalarMinimization.Brent(x =>
        {
            Assert.InRange(x, -1, 5);
            Assert.True(points.Add(x));
            return Math.Abs(x - Math.PI);
        }, -1, 5, options);
        Assert.True(result.Converged);
        Assert.Equal(points.Count, result.Evaluations);
        Assert.Equal(result.Iterations + 2, result.Evaluations);
        Assert.InRange(Math.PI, result.LowerBound, result.UpperBound);
        Assert.Equal(Math.PI, result.X, options.AbsoluteTolerance);
        Assert.InRange(result.UpperBound - result.LowerBound, 0, 2 * options.AbsoluteTolerance);
    }

    [Fact]
    public void SearchHandlesAnOverflowingIntervalWidth()
    {
        var result = ScalarMinimization.Brent(x =>
        {
            Assert.True(double.IsFinite(x));
            return Math.Abs(x / double.MaxValue - 0.25);
        }, double.MinValue, double.MaxValue, new() { AbsoluteTolerance = 0 });
        Assert.True(result.Converged);
        Assert.Equal(0.25, result.X / double.MaxValue, 2.5e-13);
    }

    [Theory]
    [InlineData(1.5, SolverStatus.EvaluationLimit)]
    [InlineData(2, SolverStatus.Converged)]
    public void OverflowingWidthsAndTolerancesAreComparedAtHalfScale(double relativeTolerance, SolverStatus status)
    {
        var options = new ScalarSolverOptions
        {
            AbsoluteTolerance = 0,
            RelativeTolerance = relativeTolerance,
            MaxEvaluations = 2,
        };
        var result = ScalarMinimization.Brent(x => x, double.MinValue, double.MaxValue, options);
        Assert.Equal(status, result.Status);
        Assert.Equal(2, result.Evaluations);
    }

    [Fact]
    public void LargeObjectiveDifferencesFallBackToGoldenSteps()
    {
        var result = ScalarMinimization.Brent(x => double.MaxValue * (Math.Abs(x - 1) - 0.75), -0.5, 2.5);
        Assert.True(result.Converged);
        Assert.Equal(1, result.X, 2e-12);
    }

    [Fact]
    public void SubnormalInputsUseRepresentableInteriorPoints()
    {
        var result = ScalarMinimization.Brent(x => Math.Abs(x / double.Epsilon - 7),
            -31 * double.Epsilon, 22 * double.Epsilon, new() { AbsoluteTolerance = 0 });
        Assert.True(result.Converged);
        Assert.Equal(7 * double.Epsilon, result.X);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public void AdjacentBoundsNeedOnlyTwoCallsEvenBelowMachinePrecision()
    {
        var result = ScalarMinimization.Brent(x => -x, 1, Math.BitIncrement(1),
            new() { AbsoluteTolerance = double.Epsilon, RelativeTolerance = 0, MaxEvaluations = 2 });
        Assert.True(result.Converged);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(Math.BitIncrement(1), result.X);
    }

    [Theory]
    [InlineData(-1022)]
    [InlineData(0)]
    [InlineData(1023)]
    public void NarrowBracketsAcrossPowersOfTwoUseDistinctSamples(int exponent)
    {
        var center = Math.ScaleB(1, exponent);
        var spacing = Math.BitIncrement(center) - center;
        var lower = center - 12 * spacing;
        var upper = center + 12 * spacing;
        var options = new ScalarSolverOptions { AbsoluteTolerance = double.Epsilon, RelativeTolerance = 0 };
        for (var target = lower; target <= upper; target = Math.BitIncrement(target))
        {
            var samples = new HashSet<double>();
            var result = ScalarMinimization.Brent(x =>
            {
                Assert.InRange(x, lower, upper);
                Assert.True(samples.Add(x));
                return Math.Abs(x - target);
            }, lower, upper, options);
            Assert.True(result.Converged);
            Assert.Equal(target, result.X);
        }
    }

    [Theory]
    [InlineData(1, 1, SolverStatus.EvaluationLimit)]
    [InlineData(1, 2, SolverStatus.EvaluationLimit)]
    [InlineData(5, 3, SolverStatus.EvaluationLimit)]
    [InlineData(1, 5, SolverStatus.IterationLimit)]
    [InlineData(4, 20, SolverStatus.IterationLimit)]
    public void BudgetsReturnTheBestEvaluatedPoint(int maxIterations, int maxEvaluations, SolverStatus status)
    {
        var samples = new Dictionary<double, double>();
        var options = new ScalarSolverOptions { MaxIterations = maxIterations, MaxEvaluations = maxEvaluations };
        var result = ScalarMinimization.Brent(x => samples[x] = Math.Abs(x - 2.25), 0, 3, options);
        Assert.False(result.Converged);
        Assert.Equal(status, result.Status);
        Assert.Equal(Math.Min(maxIterations + 2, maxEvaluations), result.Evaluations);
        Assert.Equal(samples.Count, result.Evaluations);
        Assert.Equal(Math.Max(0, result.Evaluations - 2), result.Iterations);
        Assert.Equal(samples.Values.Min(), result.Value);
        Assert.Equal(samples[result.X], result.Value);
        Assert.InRange(result.X, result.LowerBound, result.UpperBound);
    }

    [Theory]
    [InlineData(1, double.NaN)]
    [InlineData(2, double.PositiveInfinity)]
    [InlineData(3, double.NegativeInfinity)]
    [InlineData(5, double.NaN)]
    public void NonFiniteValuesReportTheOffendingSample(int invalidCall, double invalidValue)
    {
        var points = new List<double>();
        var result = ScalarMinimization.Brent(x =>
        {
            points.Add(x);
            return points.Count == invalidCall ? invalidValue : x;
        }, 1, 10);
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.Equal(invalidCall, result.Evaluations);
        Assert.Equal(invalidCall, points.Count);
        Assert.Equal(points[^1], result.X);
        Assert.Equal(invalidValue, result.Value);
        Assert.Equal(Math.Max(0, invalidCall - 2), result.Iterations);
    }

    [Fact]
    public void CallbackExceptionsPropagate()
    {
        Assert.Throws<InvalidOperationException>(() => ScalarMinimization.Brent(
            _ => throw new InvalidOperationException(), 0, 3));
    }
}
