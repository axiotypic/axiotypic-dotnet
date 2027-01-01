// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Plans a comparison of two processes with the batch models of the Workflow sample. Each batch has ten items, and the study
/// counts how many pass. The question is how often a study claims that process B is better.
/// </summary>
public sealed class BatchStudiesTests
{
    private const int Items = 10; // In each batch.
    private const double SureEnough = 0.975;

    // The simple analysis takes one pass rate for each process. If the batches of a process differ, it claims a gain too
    // often. The rates come from a separate sum in Python over every pair of totals, which the notes on the reference values
    // describe. The limits are four standard errors.
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(0.15, false)]
    [InlineData(0.15, true)]
    public void TheExactAnalysisClaimsAGainAsOftenAsTheSum(double gain, bool batchesDiffer)
    {
        const int Studies = 10_000;
        var expected = ReferenceFile.Load("batch_studies.json").GetProperty("cases").EnumerateArray().Single(item =>
            item.GetProperty("gain").GetDouble() == gain && item.GetProperty("batchesDiffer").GetBoolean() == batchesDiffer);
        var claims = expected.GetProperty("claims").GetDouble();
        var exact = new ExactAnalysis(20);
        var report = Simulate(20, Studies, gain, batchesDiffer, (data, _, _) => exact.IsClaim(data));
        var rate = report.GetRate(claim => claim);
        Assert.Equal(0, rate.Missing);
        Assert.Equal(claims, rate.Rate, 4 * Math.Sqrt(claims * (1 - claims) / Studies));
    }

    // Both runs have the same seed, so the two models analyze the same batches.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AModelOfTheDifferencesBetweenBatchesMakesFewerFalseClaims()
    {
        const int Batches = 10;
        const int Studies = 120;
        var exact = new ExactAnalysis(Batches);
        var simple = Simulate(Batches, Studies, gain: 0, batchesDiffer: true, (data, study, token) =>
            (Fit: Fit(data, study, hasSpread: false, token), Exact: exact.GetProbability(data)));
        var spread = Simulate(Batches, Studies, gain: 0, batchesDiffer: true, (data, study, token) =>
            Fit(data, study, hasSpread: true, token));
        Assert.Equal((Studies, Studies), (simple.Completed, spread.Completed));

        // The probability from one fit has a random error of at most about 0.01, so an average of 120 has one of 0.0009.
        Assert.All(simple.Outcomes, outcome => Assert.Equal(outcome.Result.Exact, outcome.Result.Fit, 0.06));
        Assert.Equal(0, simple.Outcomes.Average(outcome => outcome.Result.Fit - outcome.Result.Exact), 0.003);

        // The second model is less sure in every study that the first one counts as a claim.
        var claims = simple.Outcomes.Zip(spread.Outcomes).Where(pair => pair.First.Result.Exact > SureEnough).ToArray();
        Assert.NotEmpty(claims);
        Assert.All(claims, pair => Assert.True(pair.Second.Result < pair.First.Result.Exact));
        Assert.True(spread.GetRate(probability => probability > SureEnough).Met < claims.Length);
    }

    private static StudySimulationReport<TResult> Simulate<TResult>(int batches, int studies, double gain, bool batchesDiffer,
        Func<(int[] A, int[] B), StudyReplicate, CancellationToken, TResult> analyze) =>
        Assert.Single(StudySimulation.Run([batches], studies, seed: 726,
            generate: (size, random) => new SimulatedStudy<(int[] A, int[] B)>(
                (Count(size, 0.5, batchesDiffer, random), Count(size, 0.5 + gain, batchesDiffer, random)), gain),
            analyze, cancellationToken: TestContext.Current.CancellationToken));

    // If the batches differ, each has a pass rate of its own from a beta distribution whose two parameters add up to ten.
    private static int[] Count(int batches, double rate, bool batchesDiffer, IRandomSource random)
    {
        const double Concentration = 10;
        var rates = new BetaDistribution(rate * Concentration, (1 - rate) * Concentration);
        var passes = new int[batches];
        for (var i = 0; i < batches; i++)
        {
            passes[i] = random.NextBinomial(Items, batchesDiffer ? rates.Sample(random) : rate);
        }

        return passes;
    }

    private static double Fit((int[] A, int[] B) data, StudyReplicate study, bool hasSpread, CancellationToken token)
    {
        var model = new Model();
        var a = model.Parameter("a", new Beta(2, 2));
        var b = model.Parameter("b", new Beta(2, 2));
        model.Deterministic("gain", b - a);
        int[] passes = [.. data.A, .. data.B];
        int[] process = [.. data.A.Select(_ => 0), .. data.B.Select(_ => 1)];
        var rates = Concat(a, b)[process];
        var counts = Response.Binomial(passes, [.. passes.Select(_ => Items)]);
        if (hasSpread)
        {
            var concentration = model.Parameter("concentration", new LogNormal(2, 1));
            model.Observe("passes", BetaBinomial.FromMeanAndConcentration(rates, concentration), counts);
        }
        else
        {
            model.Observe("passes", new Binomial(rates), counts);
        }

        var options = new NutsOptions(study.AnalysisSeed) { Warmup = 500, MaxDegreeOfParallelism = 1 };
        var fit = model.Sample(options, cancellationToken: token);
        return fit.CheckSampling(null, token).Passed
            ? fit["gain"].Probability(value => value > 0)
            : throw new InvalidOperationException("The fit did not pass its checks.");
    }

    // The Beta(2, 2) prior of each process becomes Beta(2 + passes, 2 + failures).
    private sealed class ExactAnalysis
    {
        private readonly double[][] _probabilities; // By the passes of A, then those of B.

        public ExactAnalysis(int batches)
        {
            var items = Items * batches;
            // The logarithm of n! for each whole number up to the largest one in the sum.
            var logFactorials = new double[(2 * items) + 8];
            for (var n = 2; n < logFactorials.Length; n++)
            {
                logFactorials[n] = logFactorials[n - 1] + Math.Log(n);
            }

            int[] totals = [.. Enumerable.Range(0, items + 1)];
            _probabilities = [.. totals.Select(a =>
                totals.Select(b => Compare(2 + a, 2 + items - a, 2 + b, 2 + items - b)).ToArray())];

            // The probability that a Beta(ab, bb) value is larger than a Beta(aa, ba) value. The sum is finite because ab is
            // a whole number.
            double Compare(int aa, int ba, int ab, int bb)
            {
                var sum = 0.0;
                for (var i = 0; i < ab; i++)
                {
                    sum += Math.Exp(LogBeta(aa + i, ba + bb) - Math.Log(bb + i) - LogBeta(1 + i, bb) - LogBeta(aa, ba));
                }

                return sum;
            }

            double LogBeta(int x, int y) => logFactorials[x - 1] + logFactorials[y - 1] - logFactorials[x + y - 1];
        }

        public double GetProbability((int[] A, int[] B) data) => _probabilities[data.A.Sum()][data.B.Sum()];

        public bool IsClaim((int[] A, int[] B) data) => GetProbability(data) > SureEnough;
    }
}
