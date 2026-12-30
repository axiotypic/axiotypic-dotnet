// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>ReferenceValues/README.md gives the integral and the tolerances.</summary>
[Trait("Tier", "Functional")]
public sealed class DiffusionTests
{
    [Fact]
    public async Task BothLanguagesPrintTheSameResults()
    {
        var lines = await SampleProgram.OutputAsync("Diffusion.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("Diffusion.fsx"));
    }

    [Fact]
    public async Task OnlyTheSeriesForShortTimesHoldsChainsAtAFalseAnswer()
    {
        var lines = await SampleProgram.OutputAsync("Diffusion.cs");
        var chains = new SampleTable(lines, "Chain");
        var (mean, sd) = Posterior(Trials())[1];
        Assert.Equal(["0.03", "0.03", "1.00", "1.00"], chains.Rows.Select(row => row["Start"]));
        foreach (var chain in chains.Labels)
        {
            // Allow five standard errors with 100 effective draws per chain, and rounding to three decimals.
            Assert.Equal(mean, chains.Number(chain, "Both series"), (5 * sd / Math.Sqrt(100)) + 0.0005);
            if (chains.Number(chain, "Start") < 0.1)
            {
                Assert.InRange(chains.Number(chain, "11 terms"), 0.01, 0.1);
            }
            else
            {
                Assert.Equal(mean, chains.Number(chain, "11 terms"), (5 * sd / Math.Sqrt(100)) + 0.0005);
            }
        }

        Assert.Contains(SampleTable.Section(lines, "Sampling check with 11 terms"),
            line => line.StartsWith("Warning: boundary: rank R-hat ", StringComparison.Ordinal));
        Assert.Contains(SampleTable.Section(lines, "Sampling check with both series"),
            line => line.StartsWith("Every sampling check ran and found no problem.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheEstimatesMatchNumericalIntegration()
    {
        var lines = await SampleProgram.OutputAsync("Diffusion.cs");
        var table = new SampleTable(lines, "Parameter");
        var exact = Posterior(Trials());
        Assert.Equal(["drift", "boundary", "delay"], table.Labels);
        foreach (var (name, (mean, sd)) in table.Labels.Zip(exact))
        {
            // The sampling check requires 400 effective draws. A quarter of the SD is five standard errors.
            Assert.Equal(mean, table.Number(name, "Mean"), (sd / 4) + 0.0005);
            Assert.Equal(sd, table.Number(name, "SD"), (sd / 4) + 0.0005);
        }
    }

    [Fact]
    public async Task TheObservedStatisticsDescribeTheTrials()
    {
        var lines = await SampleProgram.OutputAsync("Diffusion.cs");
        var table = new SampleTable(lines, "Statistic");
        var trials = Trials();
        double[] times = [.. trials.Select(Math.Abs).Order()];
        Assert.Equal(trials.Count(trial => trial > 0) / 200.0, table.Number("Share of upper choices", "Observed"), 0.0005);
        Assert.Equal(times[99], table.Number("Median response time", "Observed"), 0.0005);
        Assert.Equal(times[179], table.Number("90% response time", "Observed"), 0.0005);
        Assert.All(table.Labels, label =>
            Assert.InRange(table.Number(label, "Observed"), table.Number(label, "5%"), table.Number(label, "95%")));
    }

    // The seed and settings of the programs.
    private static double[] Trials()
    {
        var random = new Philox(1433);
        return [.. Enumerable.Range(0, 200).Select(_ => DiffusionModel.Draw([1, 1.3, 0.3], random))];
    }

    // The posterior mean and standard deviation of the drift, the boundary distance and the delay. At each boundary
    // distance and delay the drift has a normal posterior, so only two dimensions need a grid. The density is the
    // product form of the series, which the sample's log density does not use.
    private static (double Mean, double Sd)[] Posterior(double[] trials)
    {
        const int BoundaryCells = 100, DelayCells = 120;
        const double LowestBoundary = 0.9, BoundaryStep = 0.01, DelayStep = 0.001;
        var fastest = trials.Min(Math.Abs);
        double choices = trials.Sum(Math.Sign);
        var points = new List<(double Log, double Drift, double Variance, double Boundary, double Delay)>();
        for (var i = 0; i < BoundaryCells; i++)
        {
            var boundary = LowestBoundary + ((i + 0.5) * BoundaryStep);
            for (var j = 0; j < DelayCells; j++)
            {
                var delay = fastest - ((j + 0.5) * DelayStep);
                double[] ratios = [.. trials.Select(trial => (Math.Abs(trial) - delay) / (boundary * boundary))];

                // The prior variance of the drift is 4, and the prior of the boundary distance is half-normal with scale 2.
                var variance = 1 / ((ratios.Sum() * boundary * boundary) + 0.25);
                var drift = variance * boundary * choices / 2;
                var log = (drift * drift / (2 * variance)) + (0.5 * Math.Log(variance)) - (boundary * boundary / 8)
                    - (2 * trials.Length * Math.Log(boundary)) + ratios.Sum(LogPassage);
                points.Add((log, drift, variance, boundary, delay));
            }
        }

        var largest = points.Max(point => point.Log);
        double[] weights = [.. points.Select(point => Math.Exp(point.Log - largest))];
        return [Moments(point => point.Drift, point => point.Variance), Moments(point => point.Boundary, _ => 0),
            Moments(point => point.Delay, _ => 0)];

        (double Mean, double Sd) Moments(
            Func<(double Log, double Drift, double Variance, double Boundary, double Delay), double> center,
            Func<(double Log, double Drift, double Variance, double Boundary, double Delay), double> variance)
        {
            var total = weights.Sum();
            var mean = points.Zip(weights, (point, weight) => weight * center(point)).Sum() / total;
            var square = points.Zip(weights, (point, weight) =>
                weight * (variance(point) + ((center(point) - mean) * (center(point) - mean)))).Sum() / total;
            return (mean, Math.Sqrt(square));
        }
    }

    private static double LogPassage(double ratio)
    {
        var step = Math.Exp(-1 / ratio);
        var log = (-0.5 * Math.Log(8 * Math.PI)) - (1.5 * Math.Log(ratio)) - (0.125 / ratio);
        for (var power = step; power > 1e-17; power *= step)
        {
            log += 3 * Math.Log(1 - power);
        }

        return log;
    }
}
