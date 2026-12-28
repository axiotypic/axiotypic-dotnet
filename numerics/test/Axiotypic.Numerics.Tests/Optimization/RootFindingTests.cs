// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class RootFindingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactRoots_StopAtTheFirstZeroEvenOnTheLastAllowedCall(bool brent)
    {
        foreach (var (root, budget) in new[] { (-1, 1), (1, 2), (0, 3) })
        {
            var calls = 0;
            var options = new ScalarSolverOptions { MaxEvaluations = budget, MaxIterations = 1 };
            var result = Solve(brent, x =>
            {
                calls++;
                return root - x;
            }, -1, 1, options);
            Assert.Equal(budget, calls);
            Assert.Equal(new(root, 0, root, root, Math.Max(0, budget - 2), budget, SolverStatus.Converged), result);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameSign_ReportsInvalidBracketEvenForTinyOrNearlyCoincidentInputs(bool brent)
    {
        var upper = Math.BitIncrement(1.0);
        var invalid = Solve(brent, x => -double.Epsilon * x, 1, 2);
        Assert.Equal(new(1, -double.Epsilon, 1, 2, 0, 2, SolverStatus.InvalidBracket), invalid);
        var narrow = Solve(brent, x => x, 1, upper);
        Assert.Equal(new(1, 1, 1, upper, 0, 2, SolverStatus.InvalidBracket), narrow);
        var touching = Solve(brent, x => x * x, -3, 1);
        Assert.Equal(new(1, 1, -3, 1, 0, 2, SolverStatus.InvalidBracket), touching);
        Assert.False(touching.Converged);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonFiniteFunctionValue_ReportsTheOffendingSampleAndStops(bool brent)
    {
        foreach (var (point, count) in new[] { (-1, 1), (1, 2), (0, 3) })
        {
            foreach (var badValue in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                var calls = 0;
                var result = Solve(brent, x =>
                {
                    calls++;
                    return x == point ? badValue : x;
                }, -1, 1);
                Assert.Equal(count, calls);
                Assert.Equal(
                    new(point, badValue, -1, 1, Math.Max(0, count - 2), count, SolverStatus.NonFiniteValue), result);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FunctionExceptions_PropagateUnchanged(bool brent)
    {
        var failure = new InvalidOperationException("Interior evaluation failed.");
        var exception = Assert.Throws<InvalidOperationException>(() =>
            Solve(brent, x => x == 0 ? throw failure : x, -1, 1));
        Assert.Same(failure, exception);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Budgets_IncludeInitializationAndRetainTheBestSample(bool brent)
    {
        foreach (var budget in new[] { 1, 2, 3, 5 })
        {
            var calls = 0;
            var result = Solve(brent, x =>
            {
                calls++;
                return x * x - 2;
            }, 1, 2, new() { MaxEvaluations = budget });

            Assert.Equal(SolverStatus.EvaluationLimit, result.Status);
            Assert.False(result.Converged);
            Assert.Equal(budget, calls);
            Assert.Equal(calls, result.Evaluations);
            Assert.Equal(Math.Max(budget - 2, 0), result.Iterations);
            Assert.InRange(Math.Sqrt(2), result.LowerBound, result.UpperBound);
            Assert.Equal(result.X * result.X - 2, result.Value);
            Assert.InRange(Math.Abs(result.Value), 0, 1);
        }

        var limited = Solve(brent, x => x * x - 2, 1, 2, new() { MaxIterations = 2 });
        Assert.Equal(SolverStatus.IterationLimit, limited.Status);
        Assert.Equal(2, limited.Iterations);
        Assert.Equal(4, limited.Evaluations);
        Assert.InRange(Math.Sqrt(2), limited.LowerBound, limited.UpperBound);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FiniteTrials_ShrinkTheLiveBracketWithoutRepeatingAnEvaluation(bool brent)
    {
        // A very shallow slope near zero invites consecutive unproductive secant steps.
        var left = 0.0;
        var right = 5.0;
        var count = 0;
        var result = Solve(brent, x =>
        {
            var residual = Math.Pow(x, 30) - 2;
            if (++count > 2)
            {
                Assert.InRange(x, Math.BitIncrement(left), Math.BitDecrement(right));
                if (residual < 0)
                {
                    left = x;
                }
                else
                {
                    right = x;
                }
            }

            return residual;
        }, left, right);

        Assert.True(result.Converged);
        Assert.Equal(count, result.Evaluations);
        Assert.Equal(Math.Pow(2, 1.0 / 30), result.X, 3e-12);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdjacentRepresentableEndpoints_ConvergeBelowThePrecisionFloor(bool brent)
    {
        var upper = Math.BitIncrement(1);
        var result = Solve(brent, x => 4 * (x - 1) - (upper - 1), 1, upper,
            new() { AbsoluteTolerance = double.Epsilon, RelativeTolerance = 0, MaxEvaluations = 2 });
        Assert.Equal(new(1, 1 - upper, 1, upper, 0, 2, SolverStatus.Converged), result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PositionTolerance_IsAdditiveAndRelativeToTheBestSample(bool brent)
    {
        var options = new ScalarSolverOptions { AbsoluteTolerance = 1.5, RelativeTolerance = 0.25, MaxEvaluations = 2 };
        var result = Solve(brent, x => x - 11, 10, 14, options);
        Assert.Equal(new(10, -1, 10, 14, 0, 2, SolverStatus.Converged), result);
        var wider = Solve(brent, x => x - 11, 10, 14.5, options);
        Assert.Equal(SolverStatus.EvaluationLimit, wider.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Bisection_PreservesTheMidpointOfNearlyOppositeEndpoints(bool brent)
    {
        // The width rounds to 2. The exact midpoint is half the spacing above 1.
        var midpoint = Math.ScaleB(1, -53);
        var result = Solve(brent, x => x - midpoint, -1, Math.BitIncrement(1), new() { MaxIterations = 1 });
        Assert.Equal(new(midpoint, 0, midpoint, midpoint, 1, 3, SolverStatus.Converged), result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MagnitudeExtremes_PreserveTheBracketAndAvoidFalseConvergence(bool brent)
    {
        // The full width and initial relative tolerance both overflow. A relative tolerance
        // of 1.5 times either endpoint's magnitude is still less than the actual width.
        var fullRange = Solve(brent, x => x, double.MinValue, double.MaxValue,
            new() { RelativeTolerance = 1.5 });
        Assert.Equal(new(0, 0, 0, 0, 1, 3, SolverStatus.Converged), fullRange);

        // Adding the endpoints overflows, but the width and midpoint are finite.
        var large = Solve(brent, x => x - 1.25e308, 1.1e308, 1.6e308);
        Assert.True(large.Converged);
        Assert.Equal(1.25e308, large.X, 1.3e296);

        var tiny = Solve(brent, x => x + 3 * double.Epsilon, -7 * double.Epsilon, 2 * double.Epsilon,
            new() { AbsoluteTolerance = 0, RelativeTolerance = 1e-12 });
        Assert.True(tiny.Converged);
        Assert.Equal(-3 * double.Epsilon, tiny.X);
    }

    [Fact]
    public void Brent_RecoversARepresentableStepWhenTheResidualRatioUnderflows()
    {
        var options = new ScalarSolverOptions { AbsoluteTolerance = 0, RelativeTolerance = 1e-14, MaxEvaluations = 3 };
        var result = RootFinding.Brent(x => x - 1e-300, 0, double.MaxValue, options);
        Assert.Equal(new(1e-300, 0, 1e-300, 1e-300, 1, 3, SolverStatus.Converged), result);

        // The inverse slope itself overflows but the exact root of this line is 2^-47.
        var shallow = RootFinding.Brent(x => Math.ScaleB(x, -1027) - double.Epsilon, 0, double.MaxValue, options);
        Assert.True(shallow.Converged);
        Assert.Equal(Math.ScaleB(1, -47), shallow.X);
    }

    [Fact]
    public void Brent_InterpolatesAnInverseQuadraticWithThreeDistinctOrdinates()
    {
        // Bisection gives 1, the secant through 1 and 2 gives 4/3, then the inverse quadratic
        // through those three samples gives 149/105. Both interpolation steps pass the safeguards.
        var result = RootFinding.Brent(x => x * x - 2, 0, 2, new() { MaxIterations = 3 });
        Assert.Equal(SolverStatus.IterationLimit, result.Status);
        Assert.Equal(4.0 / 3, result.LowerBound, 1e-15);
        Assert.Equal(149.0 / 105, result.UpperBound, 1e-15);
    }

    [Fact]
    public void Brent_UsesInterpolationToReduceCallsOnSmoothFunctions()
    {
        static double Function(double x) => Math.Cos(x) - x;
        var brent = RootFinding.Brent(Function, 0, 1);
        var bisection = RootFinding.Bisection(Function, 0, 1);

        Assert.True(brent.Converged && bisection.Converged);
        Assert.Equal(bisection.X, brent.X, 2e-12);
        Assert.True(2 * brent.Evaluations < bisection.Evaluations);
    }

    private static ScalarSolverResult Solve(
        bool brent, Func<double, double> function, double lower, double upper, ScalarSolverOptions? options = null)
    {
        return brent
            ? RootFinding.Brent(function, lower, upper, options)
            : RootFinding.Bisection(function, lower, upper, options);
    }
}
