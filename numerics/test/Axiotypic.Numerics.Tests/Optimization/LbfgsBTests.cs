// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

public sealed class LbfgsBTests
{
    [Fact]
    public void ReusingTheBoundArraysInTheCallbackCannotChangeTheBox()
    {
        double[] lower = [0, 0];
        double[] upper = [1, 1];
        var fit = LbfgsB.Minimize(Loss, [0.5, 0.5], lower, upper);
        Assert.True(fit.Converged);
        Assert.Equal([0, 1], fit.Point.ToArray());
        Assert.Equal(-1, fit.Value);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            lower[0] = upper[1] = 0.5;
            gradient[0] = 1;
            gradient[1] = -1;
            return point[0] - point[1];
        }
    }

    [Fact]
    public void LargeDisplacementsCanOverflowTheSlopeEvenWithUnitGradients()
    {
        var fit = LbfgsB.Minimize(Quadratic, [1e308, 1e308], [0, 0], [1e308, 1e308],
            new() { MaxEvaluations = 2 });
        Assert.True(fit.Converged);
        Assert.Equal(0, fit.Value);
        Assert.Equal(1, fit.Iterations);

        static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = point[0] / 1e308;
            gradient[1] = point[1] / 1e308;
            return 0.5 * gradient[0] * point[0] + 0.5 * gradient[1] * point[1];
        }
    }

    [Fact]
    public void ProjectionPrecedesTheFirstCallAndDoesNotChangeUserBuffers()
    {
        double[] start = [-8, 10, -9];
        double[] lower = [-1, double.NegativeInfinity, 4];
        double[] upper = [double.PositiveInfinity, 2, 4];
        var result = LbfgsB.Minimize(Linear, start, lower, upper,
            new() { MaxEvaluations = 1, GradientTolerance = 0 });
        Assert.True(result.Converged);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(0, result.ProjectedGradientNorm);
        Assert.Equal(1, result.Value);
        Assert.Equal([-8, 10, -9], start);
        Assert.Equal([-1, double.NegativeInfinity, 4], lower);
        Assert.Equal([double.PositiveInfinity, 2, 4], upper);
        start[0] = lower[0] = upper[0] = 99;
        Assert.Equal([-1, 2, 4], result.Point.ToArray());

        static double Linear(ReadOnlySpan<double> x, Span<double> gradient)
        {
            Assert.Equal([-1, 2, 4], x.ToArray());
            gradient[0] = gradient[2] = 1;
            gradient[1] = -1;
            return x[0] - x[1] + x[2];
        }
    }

    [Fact]
    public void AllCoordinatesCanBeFixedEvenWithLargeDerivatives()
    {
        var result = LbfgsB.Minimize(Sphere, [0, 0], [1e100, -1e100], [1e100, -1e100]);
        Assert.True(result.Converged);
        Assert.Equal(0, result.ProjectedGradientNorm);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal([1e100, -1e100], result.Point.ToArray());
    }

    [Fact]
    public void WithNoFiniteBoundsTheDiagnosticsMatchLbfgs()
    {
        double[] start = [-20, 8, 3];
        double[] upper = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity];
        var expected = Lbfgs.Minimize(Sphere, start);
        var actual = LbfgsB.Minimize(Sphere, start, [.. upper.Select(x => -x)], upper);
        Assert.Equal(expected.Point.ToArray(), actual.Point.ToArray());
        Assert.Equal(expected.Value, actual.Value);
        Assert.Equal(expected.GradientNorm, actual.ProjectedGradientNorm);
        Assert.Equal(expected.Iterations, actual.Iterations);
        Assert.Equal(expected.Evaluations, actual.Evaluations);
        Assert.Equal(expected.Status, actual.Status);
    }

    [Theory]
    [InlineData(1e100, 1e-8, 1e-8)]
    [InlineData(0.125, 5, 0.125)]
    public void ProjectedGradientRespectsDistanceToTheBoundAndPreservesSmallDerivatives(
        double start, double derivative, double expected)
    {
        var result = LbfgsB.Minimize((x, g) =>
        {
            g[0] = derivative;
            return derivative * x[0];
        }, [start], [0], [start], new() { MaxEvaluations = 1, GradientTolerance = 0 });
        Assert.Equal(expected, result.ProjectedGradientNorm);
        Assert.Equal(SolverStatus.EvaluationLimit, result.Status);
    }

    [Fact]
    public void BoundCanBecomeFreeAfterAMoveInAnotherCoordinate()
    {
        // At (0, 4) the gradient pushes x against 0. After y moves, x must be released.
        var result = LbfgsB.Minimize(Quadratic, [0, 4], [0, -3], [1, 4]);
        Assert.True(result.Converged);
        Assert.Equal(1, result.Point.Span[0]);
        Assert.Equal(0, result.Point.Span[1], 1e-6);

        static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var a = point[0] + point[1] - 1;
            var b = point[0] - 2;
            gradient[0] = a + b;
            gradient[1] = a;
            return 0.5 * (a * a + b * b);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public void HistoryWrapsWithFreeAndActiveCoordinates(int history)
    {
        double[] weights = [1, 4, 20, 100, 200];
        var options = new LbfgsOptions { HistorySize = history, MaxIterations = 2000 };
        var result = LbfgsB.Minimize(Objective, new double[5], [-1, -1, -1, -1, -1], [2, 3, 4, 5, 4], options);
        Assert.True(result.Converged, $"{result.Status} with projected norm {result.ProjectedGradientNorm}");
        Assert.True(result.Iterations > history);
        for (var i = 0; i < weights.Length; i++)
        {
            Assert.Equal(Math.Min(i + 1, 4), result.Point.Span[i], options.GradientTolerance / weights[i]);
        }

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var cost = 0.0;
            for (var i = 0; i < weights.Length; i++)
            {
                var residual = point[i] - (i + 1);
                gradient[i] = weights[i] * residual;
                cost += residual * gradient[i];
            }

            return 0.5 * cost;
        }
    }

    [Fact]
    public void ManyCoordinatesCanReachTheSameBreakpointTogether()
    {
        const int n = 20000;
        var upper = new double[n];
        Array.Fill(upper, 2);
        var result = LbfgsB.Minimize(Quadratic, new double[n], new double[n], upper, new() { HistorySize = 2 });
        Assert.True(result.Converged);
        Assert.Equal(2, result.Iterations);
        Assert.Equal(2 * n, result.Value);
        Assert.Equal(0, result.ProjectedGradientNorm);

        static double Quadratic(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var cost = 0.0;
            for (var i = 0; i < point.Length; i++)
            {
                gradient[i] = point[i] - 4;
                cost += gradient[i] * gradient[i];
            }

            return 0.5 * cost;
        }
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e-160)]
    [InlineData(1e160)]
    [InlineData(1e200)]
    public void ScaledCorrectionPairRecoversTheCurvatureInTwoSteps(double weight)
    {
        var options = new LbfgsOptions { GradientTolerance = weight * 1e-12, MaxEvaluations = 3 };
        var fit = LbfgsB.Minimize(Quadratic, [0], [-1], [double.PositiveInfinity], options);
        Assert.True(fit.Converged);
        Assert.Equal(2, fit.Iterations);
        Assert.Equal(4, fit.Point.Span[0], 1e-12);

        double Quadratic(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var residual = x[0] - 4;
            gradient[0] = weight * residual;
            return 0.5 * residual * gradient[0];
        }
    }

    [Fact]
    public void ChangesInFixedCoordinateDerivativesDoNotCorruptTheModel()
    {
        var fit = LbfgsB.Minimize(Loss, [0, 1], [0, 0], [5, 0], new() { MaxEvaluations = 3 });
        Assert.True(fit.Converged);
        Assert.Equal([4, 0], fit.Point.ToArray());

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] - 4 + 1e200 * x[1];
            gradient[1] = 1e200 * x[0];
            return 0.5 * (x[0] - 4) * (x[0] - 4) + gradient[1] * x[1];
        }
    }

    [Fact]
    public void FiniteFeasibleEndpointsMayBeMoreThanDoubleMaxValueApart()
    {
        var result = LbfgsB.Minimize((x, gradient) =>
        {
            Assert.InRange(x[0], -1e308, 1e308);
            gradient[0] = -0.5;
            return -0.5 * x[0];
        }, [-1e308], [-1e308], [1e308], new() { GradientTolerance = 0 });
        Assert.True(result.Converged);
        Assert.Equal(1e308, result.Point.Span[0]);
        Assert.Equal(-5e307, result.Value);
    }

    [Fact]
    public void OverflowingFirstTrialDoesNotPreventBacktrackingToAFiniteMinimum()
    {
        var fit = LbfgsB.Minimize(Loss, [1e308], [0], [double.PositiveInfinity]);
        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(1.1, fit.Point.Span[0] / 1e308, 1e-12);

        static double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            Assert.True(double.IsFinite(point[0]));
            gradient[0] = point[0] / 1e308 - 1.1;
            return 5e307 * gradient[0] * gradient[0];
        }
    }

    [Fact]
    public void LargeGradientsAllowAnOverflowingInitialDotProduct()
    {
        var result = LbfgsB.Minimize(Loss, [1, 1], [0, 0], [2, 2]);
        Assert.True(result.Converged);
        Assert.Equal(0, result.Value);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 1e308 * x[0];
            gradient[1] = 1e308 * x[1];
            return 0.5 * gradient[0] * x[0] + 0.5 * gradient[1] * x[1];
        }
    }

    [Fact]
    public void TinyStepWithALargeFixedDerivativePreservesTheDescentDirection()
    {
        var result = LbfgsB.Minimize((x, gradient) =>
        {
            gradient[0] = -1e-200;
            gradient[1] = 1e200;
            return -1e-200 * x[0] + 1e200 * x[1];
        }, [0, 0], [0, 0], [1e-200, 0], new() { GradientTolerance = 0 });
        Assert.True(result.Converged);
        Assert.Equal([1e-200, 0], result.Point.ToArray());
    }

    [Theory]
    [InlineData(0.125)]
    [InlineData(0.51)]
    [InlineData(128)]
    public void InteriorLineSearchRequiresBothStrongWolfeConditions(double target)
    {
        var result = LbfgsB.Minimize(Quadratic, [0], [0], [256], new() { MaxIterations = 1 });
        Assert.Equal(1, result.Iterations);
        Assert.True(result.Evaluations > 2);
        var step = result.Point.Span[0];
        Assert.True(step > 0 && step < 256);
        Assert.True(result.Value <= 0.5 * target * target - 1e-4 * step * target);
        Assert.True(Math.Abs(step - target) <= 0.9 * target);

        double Quadratic(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] - target;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Fact]
    public void DecreasingLinearCostExpandsToTheBoundWithoutRequiringCurvature()
    {
        var result = LbfgsB.Minimize(Linear, [0], [0], [7]);
        Assert.True(result.Converged);
        Assert.Equal(1, result.Iterations);
        Assert.True(result.Evaluations > 2);
        Assert.Equal(7, result.Point.Span[0]);
        Assert.Equal(-7, result.Value);
        Assert.Equal(0, result.ProjectedGradientNorm);
    }

    [Theory]
    [InlineData(20, 3, SolverStatus.LineSearchFailed)]
    [InlineData(4, 10, SolverStatus.EvaluationLimit)]
    public void UnboundedDescentRequiresCurvatureAwayFromAnEndpoint(int total, int perSearch, SolverStatus expected)
    {
        var result = LbfgsB.Minimize(Linear, [0], [0], [double.PositiveInfinity],
            new() { MaxEvaluations = total, MaxLineSearchEvaluations = perSearch });
        Assert.Equal(expected, result.Status);
        Assert.Equal(4, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(0, result.Point.Span[0]);
    }

    [Theory]
    [InlineData(5, 5, SolverStatus.EvaluationLimit)] // Spent before the retry
    [InlineData(6, 6, SolverStatus.EvaluationLimit)] // Spent during the retry
    [InlineData(100, 8, SolverStatus.LineSearchFailed)]
    public void AFailedDirectionIsRetriedOnceWithoutCurvature(int total, int calls, SolverStatus expected)
    {
        // The first step is acceptable. Every other point has a higher loss.
        var result = LbfgsB.Minimize(Loss, [0], [0], [double.PositiveInfinity],
            new() { MaxEvaluations = total, MaxLineSearchEvaluations = 3 });
        Assert.Equal(expected, result.Status);
        Assert.Equal(calls, result.Evaluations);
        Assert.Equal(1, result.Iterations);
        Assert.Equal(1, result.Point.Span[0]);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] == 0 ? -1 : -0.5;
            return x[0] == 0 ? 0 : x[0] == 1 ? -1 : 10;
        }
    }

    [Theory]
    [InlineData(1, 100, SolverStatus.IterationLimit)]
    [InlineData(100, 2, SolverStatus.EvaluationLimit)]
    public void WorkLimitsReturnTheLastAcceptedPoint(int iterations, int evaluations, SolverStatus expected)
    {
        var result = LbfgsB.Minimize(Loss, [0], [-1], [5],
            new() { MaxIterations = iterations, MaxEvaluations = evaluations });
        Assert.False(result.Converged);
        Assert.Equal(expected, result.Status);
        Assert.Equal(1, result.Iterations);
        Assert.Equal(2, result.Evaluations);
        Assert.Equal(1, result.Point.Span[0]);
        Assert.Equal(4.5, result.Value);
        Assert.Equal(3, result.ProjectedGradientNorm);

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = x[0] - 4;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Fact]
    public void NonFiniteTrialsAreBracketedAndRetriedInsideTheBox()
    {
        var rejected = 0;
        var result = LbfgsB.Minimize(Loss, [0], [0], [1]);
        Assert.True(rejected > 0);
        Assert.True(result.Converged);
        Assert.Equal(0.125, result.Point.Span[0], 1e-12);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            Assert.InRange(point[0], 0, 1);
            if (point[0] >= 0.5)
            {
                rejected++;
                return double.NaN;
            }

            gradient[0] = point[0] - 0.125;
            return 0.5 * gradient[0] * gradient[0];
        }
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(0, double.NegativeInfinity)]
    [InlineData(0, double.NaN)]
    public void NonFiniteInitialValueOrDerivativePrecludesConvergenceEvenOnAFixedBound(double value, double derivative)
    {
        var result = LbfgsB.Minimize((_, gradient) =>
        {
            gradient[0] = derivative;
            return value;
        }, [-1], [0], [0]);
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.Equal(1, result.Evaluations);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(0, result.Point.Span[0]);
    }

    [Fact]
    public void MissingTrialDerivativeCannotReuseTheLastGradient()
    {
        var result = LbfgsB.Minimize((x, gradient) =>
        {
            if (x[0] == 0)
            {
                gradient[0] = -1;
            }

            return -x[0];
        }, [0], [0], [1], new() { MaxLineSearchEvaluations = 3 });
        Assert.Equal(SolverStatus.NonFiniteValue, result.Status);
        Assert.Equal(4, result.Evaluations);
        Assert.Equal(0, result.Point.Span[0]);
        Assert.Equal(1, result.ProjectedGradientNorm);
    }

    [Fact]
    public void NoRepresentableProgressIsReportedAsStagnation()
    {
        var result = LbfgsB.Minimize((x, gradient) =>
        {
            gradient[0] = 1;
            return x[0] == 1 ? 0 : 1;
        }, [1], [0], [1], new() { MaxLineSearchEvaluations = 100 });
        Assert.Equal(SolverStatus.Stagnation, result.Status);
        Assert.Equal(0, result.Iterations);
        Assert.Equal(1, result.Point.Span[0]);
    }

    [Fact]
    public void ObjectiveExceptionsPropagate()
    {
        var expected = new InvalidOperationException();
        var actual = Assert.Throws<InvalidOperationException>(() =>
            LbfgsB.Minimize((_, _) => throw expected, [0], [0], [1]));
        Assert.Same(expected, actual);
    }

    [Fact]
    public void InvalidArgumentsThrowBeforeEvaluation()
    {
        Assert.Throws<ArgumentNullException>(() => LbfgsB.Minimize(null!, [0], [0], [1]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [], [], []));
        Assert.Throws<ArgumentException>("lowerBounds", () => LbfgsB.Minimize(Sphere, [0], [], [1]));
        Assert.Throws<ArgumentException>("upperBounds", () => LbfgsB.Minimize(Sphere, [0], [0], [1, 1]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [double.NaN], [0], [1]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [double.NegativeInfinity], [0], [1]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [0], [double.NaN], [1]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [0], [0], [double.NaN]));
        Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [0], [2], [1]));
        foreach (var bound in new[] { double.NegativeInfinity, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentException>(() => LbfgsB.Minimize(Sphere, [0], [bound], [bound]));
        }
    }

    [Fact]
    public void InvalidOptionsThrowBeforeEvaluation()
    {
        LbfgsOptions[] invalid =
        [
            new() { MaxIterations = 0 },
            new() { MaxEvaluations = -1 },
            new() { MaxLineSearchEvaluations = 0 },
            new() { HistorySize = 0 },
            new() { GradientTolerance = -1 },
            new() { GradientTolerance = double.NaN },
            new() { GradientTolerance = double.PositiveInfinity },
            new() { HistorySize = int.MaxValue, MaxIterations = int.MaxValue, MaxEvaluations = int.MaxValue },
        ];
        foreach (var options in invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                LbfgsB.Minimize((_, _) => throw new InvalidOperationException(), [0], [0], [1], options));
        }
    }

    private static double Sphere(ReadOnlySpan<double> x, Span<double> gradient)
    {
        x.CopyTo(gradient);
        var sum = 0.0;
        foreach (var value in x)
        {
            sum += value * value;
        }

        return 0.5 * sum;
    }

    private static double Linear(ReadOnlySpan<double> x, Span<double> gradient)
    {
        gradient[0] = -1;
        return -x[0];
    }
}
