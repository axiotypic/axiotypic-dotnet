// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Optimization;

/// <summary>Checks L-BFGS and L-BFGS-B on losses whose rounding error hides the last steps.</summary>
public sealed class RoundedLossTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlainSumOverManyRowsConverges(bool bounded)
    {
        // With one yes or no predictor, the fitted probability of each group is its share of successes.
        const int rows = 300_000;
        for (var seed = 0UL; seed < 10; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var (x, y) = (new double[rows], new double[rows]);
            var (count, successes) = (new int[2], new int[2]);
            for (var i = 0; i < rows; i++)
            {
                var group = random.NextDouble() < 0.5 ? 0 : 1;
                var success = random.NextDouble() < (group == 0 ? 0.57 : 0.78);
                (x[i], y[i]) = (group, success ? 1 : 0);
                count[group]++;
                successes[group] += success ? 1 : 0;
            }

            var intercept = LogOdds(0);
            double[] expected = [intercept, LogOdds(1) - intercept];

            // The smallest curvature is above 10,000, so a gradient of 1e-6 leaves an error below 1e-9.
            AssertConverged(bounded, Loss, expected, 1e-9, 30, $"seed {seed}");

            double LogOdds(int group) => Math.Log((double)successes[group] / (count[group] - successes[group]));

            double Loss(ReadOnlySpan<double> point, Span<double> gradient)
            {
                var (sum, g0, g1) = (0.0, 0.0, 0.0);
                for (var i = 0; i < rows; i++)
                {
                    var eta = point[0] + point[1] * x[i];
                    sum += Math.Max(eta, 0) - y[i] * eta + Math.Log(1 + Math.Exp(-Math.Abs(eta)));
                    var residual = 1 / (1 + Math.Exp(-eta)) - y[i];
                    g0 += residual;
                    g1 += residual * x[i];
                }

                (gradient[0], gradient[1]) = (g0, g1);
                return sum;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CorrelatedPredictorsConverge(bool bounded)
    {
        // A step can bring the point closer to the minimum without halving the largest derivative. Every row appears
        // twice, with opposite errors. The errors then cancel in every normal equation, so the coefficients that
        // generated the data are the exact least-squares fit.
        const int pairs = 5_000;
        const int predictors = 10;
        for (var seed = 0UL; seed < 10; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var (x, error) = (new double[pairs * predictors], new double[pairs]);
            for (var i = 0; i < pairs; i++)
            {
                var previous = 0.0;
                for (var j = 0; j < predictors; j++)
                {
                    previous = 0.95 * previous + 0.5 * (2 * random.NextDouble() - 1);
                    x[i * predictors + j] = previous;
                }

                error[i] = 2 * random.NextDouble() - 1;
            }

            var expected = new double[predictors];
            for (var j = 0; j < predictors; j++)
            {
                expected[j] = 1.0 / (j + 1);
            }

            // The smallest curvature is about 500, and rounding of the data moves the fit by far less than the tolerance.
            AssertConverged(bounded, Loss, expected, 1e-7, 200, $"seed {seed}");

            double Loss(ReadOnlySpan<double> point, Span<double> gradient)
            {
                gradient.Clear();
                var sum = 0.0;
                for (var i = 0; i < pairs; i++)
                {
                    var row = x.AsSpan(i * predictors, predictors);
                    var difference = 0.0;
                    for (var j = 0; j < predictors; j++)
                    {
                        difference += (point[j] - expected[j]) * row[j];
                    }

                    var (above, below) = (difference + error[i], difference - error[i]);
                    sum += 0.5 * above * above;
                    sum += 0.5 * below * below;
                    for (var j = 0; j < predictors; j++)
                    {
                        gradient[j] += (above + below) * row[j];
                    }
                }

                return sum;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeConstantDoesNotMakeAFailedSearchConverge(bool bounded)
    {
        // The constant hides the change of the first steps, but the slope never becomes flatter.
        var (status, evaluations, point) = Search(bounded, Linear, [0], new());
        Assert.Equal(SolverStatus.LineSearchFailed, status);
        Assert.Equal(41, evaluations);
        Assert.Equal(0, point[0]);

        static double Linear(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient[0] = -1;
            return 1e12 - point[0];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AToleranceBelowTheRoundingErrorOfTheGradientEndsTheSearch(bool bounded)
    {
        // Rounding sets the gradient to about 1e-14 at best. Without a limit, a search can use all 10,000 evaluations.
        const int rows = 2_000;
        for (var seed = 0UL; seed < 20; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var (x, y) = (new double[rows], new double[rows]);
            for (var i = 0; i < rows; i++)
            {
                x[i] = 2 * random.NextDouble() - 1;
                y[i] = 0.3 + x[i] + 2 * random.NextDouble() - 1;
            }

            var (status, evaluations, _) = Search(bounded, Loss, [0, 0], new() { GradientTolerance = 1e-17 });
            Assert.True(status is SolverStatus.Converged or SolverStatus.Stagnation or SolverStatus.LineSearchFailed,
                $"seed {seed}: {status}");
            Assert.True(evaluations < 1_000, $"seed {seed}: {evaluations} evaluations");

            double Loss(ReadOnlySpan<double> point, Span<double> gradient)
            {
                var (sum, g0, g1) = (0.0, 0.0, 0.0);
                for (var i = 0; i < rows; i++)
                {
                    var residual = point[0] + point[1] * x[i] - y[i];
                    sum += 0.5 * residual * residual;
                    g0 += residual;
                    g1 += residual * x[i];
                }

                (gradient[0], gradient[1]) = (g0, g1);
                return sum;
            }
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 2e9)]
    [InlineData(true, 2e9)]
    public void ALargeConstantDoesNotHideAClimbToAMaximum(bool bounded, double constant)
    {
        // The first trial lands on the maximum at 1, where the slope is zero. The loss is 0.5 higher there than at the
        // start, which is less than the allowance for rounding with the constant. The minimum is at 1 - sqrt(3) / 2.
        var (status, _, point) = Search(bounded, Quartic, [0], new());
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(1 - Math.Sqrt(3) / 2, point[0], 1e-6);

        double Quartic(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var t = x[0] - 1;
            gradient[0] = 4 * t * t * t - 3 * t;
            return constant + t * t * t * t - 1.5 * t * t;
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1e12)]
    [InlineData(true, 1e12)]
    public void ALargeConstantDoesNotHideAStepAcrossSeveralBends(bool bounded, double constant)
    {
        // A long step can end on the maximum at 0, with slopes at its start and middle that look like a descent. The
        // constant makes the allowance for rounding larger than any change in the rest of the loss.
        const double start = 2;
        var (status, _, point) = Search(bounded, Waves, [start], new());
        Assert.Equal(SolverStatus.Converged, status);
        Assert.True(0.1 - 25 * Math.Cos(5 * point[0]) > 0, $"{point[0]} is not a minimum");
        Assert.True(Varying(point[0]) < Varying(start), $"The loss is higher at {point[0]}");

        double Waves(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 0.1 * x[0] - 5 * Math.Sin(5 * x[0]);
            return constant + Varying(x[0]);
        }

        static double Varying(double x) => 0.05 * x * x + Math.Cos(5 * x);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASearchThatStillMovesIsNotStoppedWithoutALowerLossOrGradient(bool bounded)
    {
        // Each parameter depends only on its neighbors, so the middle of the gradient keeps its first value until a change
        // arrives from the ends. The constant hides the decrease in the loss meanwhile. The equations
        // -x[i-1] + 2x[i] - x[i+1] = force / stiffness have the solution x[i] = (i + 1)(n - i) force / (2 stiffness).
        const int n = 200;
        const double stiffness = 1e6;
        const double force = 1e-5;
        var (status, _, point) = Search(bounded, Chain, new double[n], new());
        Assert.Equal(SolverStatus.Converged, status);

        // A gradient of 1e-6 is a tenth of the force, so each parameter can be wrong by a tenth.
        for (var i = 0; i < n; i++)
        {
            var expected = (i + 1.0) * (n - i) * force / (2 * stiffness);
            Assert.Equal(expected, point[i], 0.1001 * expected);
        }

        static double Chain(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var sum = 0.0;
            for (var i = 0; i < n; i++)
            {
                var left = x[i] - (i == 0 ? 0 : x[i - 1]);
                var right = x[i] - (i == n - 1 ? 0 : x[i + 1]);
                gradient[i] = stiffness * (left + right) - force;
                sum += 0.5 * stiffness * left * left - force * x[i];
            }

            return 1e6 + (sum + 0.5 * stiffness * x[^1] * x[^1]);
        }
    }

    [Fact]
    public void AHundredEvaluationsWithoutProgressEndTheSearch()
    {
        double[] start = [1, 1e6];
        double[] still = [1 + 1e-9, 1e6];
        double[] moved = [1 + 1e-7, 1e6];
        var plateau = new RoundingPlateau(1, 1);
        Assert.Null(plateau.Advance(start, still, 1, 1, 100));
        Assert.Null(plateau.Advance(start, still, 2, 0.9, 101)); // A lower gradient starts the count again.
        Assert.Null(plateau.Advance(start, still, 1, 0.9, 200));
        Assert.Null(plateau.Advance(start, still, 0.5, 2, 201)); // So does a lower loss, even with a larger gradient.
        Assert.Null(plateau.Advance(start, still, 0.6, 0.95, 300)); // Neither of these is the lowest so far.
        Assert.Null(plateau.Advance(start, moved, 0.6, 0.95, 301)); // So does movement in the smaller parameter.
        Assert.Null(plateau.Advance(start, still, 0.5, 0.9, 400));
        Assert.Equal(SolverStatus.Stagnation, plateau.Advance(start, still, 0.5, 0.9, 401));
    }

    private static void AssertConverged(bool bounded, ObjectiveGradient loss, double[] expected, double tolerance,
        int maxEvaluations, string label)
    {
        var (status, evaluations, point) = Search(bounded, loss, new double[expected.Length], new());
        Assert.True(status == SolverStatus.Converged, $"{label}: {status} after {evaluations} evaluations");
        Assert.True(evaluations <= maxEvaluations, $"{label}: {evaluations} evaluations");
        for (var j = 0; j < expected.Length; j++)
        {
            Assert.Equal(expected[j], point[j], tolerance);
        }
    }

    // The bounds are far from every solution here, but they keep L-BFGS-B from calling L-BFGS.
    private static (SolverStatus Status, int Evaluations, double[] Point) Search(bool bounded, ObjectiveGradient loss,
        double[] start, LbfgsOptions options)
    {
        if (!bounded)
        {
            var free = Lbfgs.Minimize(loss, start, options);
            return (free.Status, free.Evaluations, free.Point.ToArray());
        }

        var (lower, upper) = (new double[start.Length], new double[start.Length]);
        Array.Fill(lower, -1e15);
        Array.Fill(upper, double.PositiveInfinity);
        var result = LbfgsB.Minimize(loss, start, lower, upper, options);
        return (result.Status, result.Evaluations, result.Point.ToArray());
    }
}
