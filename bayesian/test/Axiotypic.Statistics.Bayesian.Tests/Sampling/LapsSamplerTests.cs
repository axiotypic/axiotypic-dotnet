// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class LapsSamplerTests
{
    private const double NarrowDeviation = 0.005;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0.05)]
    [InlineData(1.5)]
    public void TurnMatchesTheDifferentialEquationAtAFixedPosition(double step)
    {
        // Equation 2 at a fixed position is du/dt = (g − u(u·g)) / (d − 1). The kinetic energy grows at the rate u·g.
        // Integrate both with the classical fourth-order Runge–Kutta method. The deviations multiply the gradient.
        double[] gradient = [3, -1, 0.5];
        double[] deviations = [0.5, 2, 1];
        double[] state = [0.6, 0, 0.8, 0];
        const int Steps = 2000;
        for (var i = 0; i < Steps; i++)
        {
            var h = step / Steps;
            var a = Slope(state);
            var b = Slope(Add(state, a, h / 2));
            var c = Slope(Add(state, b, h / 2));
            var e = Slope(Add(state, c, h));
            state = [.. state.Select((value, j) => value + (h / 6 * (a[j] + (2 * b[j]) + (2 * c[j]) + e[j])))];
        }

        double[] velocity = [0.6, 0, 0.8];
        var change = LapsSampler.Turn(velocity, gradient, deviations, step);

        Assert.Equal(state[3], change, 1e-10);
        for (var i = 0; i < velocity.Length; i++)
        {
            Assert.Equal(state[i], velocity[i], 1e-10);
        }

        double[] Slope(double[] u)
        {
            var along = Enumerable.Range(0, 3).Sum(i => u[i] * deviations[i] * gradient[i]);
            return [.. Enumerable.Range(0, 3).Select(i => ((deviations[i] * gradient[i]) - (u[i] * along)) / 2), along];
        }

        static double[] Add(double[] x, double[] slope, double h) =>
            [.. x.Select((value, i) => value + (h * slope[i]))];
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    public void StepAndTransitionLimitsCannotBeNegative(int steps, int transitions)
    {
        var problem = LapsProblem.Rotated();
        var options = new LapsOptions(3, 32) { UnadjustedLimit = steps, AdjustedTransitions = transitions };

        Assert.Throws<ArgumentOutOfRangeException>("options", () => new LapsSampler(problem.Density, options));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AShortRunCannotInferStabilityFromOneStep(int limit)
    {
        var problem = LapsProblem.Rotated();
        var options = new LapsOptions(3, 32) { UnadjustedLimit = limit, AdjustedTransitions = 1 };
        var result = new LapsSampler(problem.Density, options).Run(cancellationToken: Token);

        Assert.Equal(limit, result.UnadjustedSteps);
        Assert.Equal(1 + limit + 30, result.CallsPerChain);
    }

    [Fact]
    public void AMetropolisTestKeepsExactDrawsExactWithALargeStep()
    {
        // Start every chain at an exact draw and make one transition. The first step is 0.01√d over the deviation, so
        // this narrow target makes it large enough to reject many proposals. The test must then reject the right share
        // and leave the second moment where it was.
        const int Chains = 20000;
        const int Coordinates = 10;
        var problem = LapsProblem.Independent(Coordinates, NarrowDeviation, NarrowDeviation);
        var starts = new double[Chains * Coordinates];
        NormalDistribution.Standard.Sample(starts, PhiloxStreams.Create(11, RandomStreamOperation.BayesianPrior));
        for (var i = 0; i < starts.Length; i++)
        {
            starts[i] *= NarrowDeviation;
        }

        var options = new LapsOptions(11, Chains) { UnadjustedLimit = 0, AdjustedTransitions = 1 };
        var result = new LapsSampler(problem.Density, options).Run(starts, cancellationToken: Token);

        // A chain that rejects its proposal stays at its start. The count is binomial, or less variable.
        var kept = Enumerable.Range(0, Chains)
            .Count(chain => result.Positions[chain * Coordinates] == starts[chain * Coordinates]);
        Assert.InRange(result.Acceptance, 0.2, 0.8);
        Assert.Equal(1 - result.Acceptance, (double)kept / Chains, 5 * 0.5 / Math.Sqrt(Chains));

        // The coordinates are alike, so pool them. The square of a standard normal has mean 1 and variance 2.
        var square = result.Positions.Average(x => x * x) / (NarrowDeviation * NarrowDeviation);
        Assert.Equal(1, square, 5 * Math.Sqrt(2.0 / result.Positions.Length));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ChainsFromWideStartsReachTheTarget()
    {
        const int Chains = 2048;
        LapsProblem[] problems =
            [LapsProblem.Independent(2, 0.25, 4), LapsProblem.Rotated(), LapsProblem.Funnel(centered: false)];
        foreach (var problem in problems)
        {
            var result = new LapsSampler(problem.Density, new(5, Chains)).Run(cancellationToken: Token);
            Assert.True(result.Switched && result.Froze, problem.Name);
            Assert.Equal(1 + result.UnadjustedSteps + (16 * 30), result.CallsPerChain);
            AssertMoments(problem, result.Positions, Chains);
        }
    }

    [Fact]
    public void ThePublishedRuleRunsToTheLimitWhereTheRuleInTheCodeSwitches()
    {
        // With 256 chains the noise in a mean square is close to √(2/256) = 0.09 of its value. That is above the
        // published limit of 0.01 and below the limit of √0.01 = 0.1 that the code applies.
        var problem = LapsProblem.Independent(2, 0.25, 4);
        var published = new LapsSampler(problem.Density, new(1, 256) { Rules = LapsRules.Published })
            .Run(cancellationToken: Token);
        var code = new LapsSampler(problem.Density, new(1, 256)).Run(cancellationToken: Token);

        Assert.False(published.Switched);
        Assert.Equal(500, published.UnadjustedSteps);
        Assert.True(code.Switched);
        Assert.InRange(code.UnadjustedSteps, 101, 300);
    }

    [Fact]
    public void WantedEnergyVarianceFollowsEachSource()
    {
        // Equation 8 with C = 0.025. At a loss of 40, C times the loss is 1 and F(1) = 4 / (1 + 1)² = 1.
        Assert.Equal(1, LapsSampler.WantedEnergyVariance(40, LapsRules.Published), 1e-14);
        // BlackJAX uses 0.1 × loss^(3/8), and 256^(3/8) = 8.
        Assert.Equal(0.8, LapsSampler.WantedEnergyVariance(256, LapsRules.BlackJax), 1e-14);
    }

    [Fact]
    public void OneAndFourWorkersGiveTheSameDraws()
    {
        var problem = LapsProblem.Funnel(centered: true);
        var options = new LapsOptions(3, 130) { UnadjustedLimit = 100, AdjustedTransitions = 4 };
        var one = new LapsSampler(problem.Density, options with { Workers = 1 }).Run(cancellationToken: Token);
        var four = new LapsSampler(problem.Density, options).Run(cancellationToken: Token);

        Assert.Equal(one.Positions, four.Positions);
        Assert.Equal(one.UnadjustedSteps, four.UnadjustedSteps);
        Assert.Equal(one.Acceptance, four.Acceptance);
    }

    [Fact]
    public void OneCoordinateIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new LapsSampler(new StandardNormalDensity(), new(1, 256)));

    [Fact]
    public void ACanceledRunStops()
    {
        var problem = LapsProblem.Rotated();
        using var source = new CancellationTokenSource();
        var updates = 0;
        void Stop(int calls, double[] positions)
        {
            updates++;
            source.Cancel();
        }

        Assert.Throws<OperationCanceledException>(() =>
            new LapsSampler(problem.Density, new(1, 256)).Run(observe: Stop, cancellationToken: source.Token));
        Assert.Equal(1, updates);
    }

    [Fact]
    public void GradientsMatchCentralDifferences()
    {
        LapsProblem[] problems = [LapsProblem.Independent(50, 0.1, 10), LapsProblem.Rotated(), LapsProblem.Funnel(true),
            LapsProblem.Funnel(false), LapsProblem.Logistic()];
        foreach (var (name, density, _, _) in problems)
        {
            double[] position = [.. Enumerable.Range(0, density.CoordinateCount).Select(i => 0.3 + (0.1 * (i % 5)))];
            var gradient = new double[position.Length];
            var scratch = new double[position.Length];
            density.Evaluate(position, gradient);
            for (var i = 0; i < position.Length; i++)
            {
                const double H = 1e-5;
                var center = position[i];
                position[i] = center + H;
                var above = density.Evaluate(position, scratch);
                position[i] = center - H;
                var below = density.Evaluate(position, scratch);
                position[i] = center;
                Assert.True(Math.Abs(((above - below) / (2 * H)) - gradient[i]) < 1e-6 * (1 + Math.Abs(gradient[i])),
                    $"{name}, coordinate {i}");
            }
        }
    }

    [Fact]
    public void ErrorsAreInUnitsOfTheVariance()
    {
        // Two draws of ω, 0 and 6, have mean 3 and mean square 18. The exact values are 0 and 9. Their variances are 9
        // and 162.
        var positions = new double[20];
        positions[10] = 6;
        var (means, squares) = LapsProblem.Funnel(false).Errors(positions);
        Assert.Equal(1, Assert.Single(means), 1e-14);
        Assert.Equal(0.5, Assert.Single(squares), 1e-14);
    }

    [Fact]
    public void TheSummaryDividesCostsAndInformation()
    {
        LapsFit Fit(string method, double calls, double? warmup, double milliseconds, double error) =>
            new("model", method, 1, calls, calls / 4, warmup, milliseconds, error, error, null, null, false);
        var summary = LapsTrial.Summarize([
            Fit("NUTS", 1000, 50, 2, 0.001), Fit("LAPS", 6000, null, 8, 0.002),
            Fit("NUTS", 3000, 150, 4, 0.003), Fit("LAPS", 6000, null, 10, 0.006)]);

        // The average calls are 2,000 and 6,000. The average errors are 0.002 and 0.004, so 500 and 250 draws. The median
        // times are 3 and 9 ms.
        Assert.Equal(500, summary.Nuts.Draws, 1e-9);
        Assert.Equal(250, summary.Laps.Draws, 1e-9);
        Assert.Equal(3, summary.TimeRatio, 1e-12);
        Assert.Equal(6, summary.InformationRatio, 1e-12);
        Assert.Equal(60, summary.BreakEvenCores, 1e-12);
    }

    // Approximate five standard errors by treating chains as independent despite their shared tuning.
    private static void AssertMoments(LapsProblem problem, double[] positions, int chains)
    {
        var (means, squares) = problem.Errors(positions);
        Assert.All(means.Concat(squares), error => Assert.InRange(error, 0, 25.0 / chains));
    }
}
