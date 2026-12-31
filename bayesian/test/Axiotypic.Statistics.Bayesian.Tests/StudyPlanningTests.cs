// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Plans a study of two groups with a Bayesian analysis whose answer is known. The closed form is in
/// docs/power-analysis-plan.md. Scores have a standard deviation of 1.
/// </summary>
public sealed class StudyPlanningTests
{
    private const int Size = 63;            // In each group.
    private const double Variance = 2.0 / Size; // Of the difference between the two averages.
    private const double PriorSd = 0.5;
    private const double SureEnough = 0.975;

    // The rates come from a separate calculation in Python: the closed form for a claim, and a sum over the possible
    // gains above zero for a claim that is right. The limits are four standard errors.
    [Theory]
    [InlineData(0.5, 0, 0.765944, 0.765944)]
    [InlineData(0.5, 0.3, 0.644495, 0.644199)]
    [InlineData(0, 0.3, 0.144007, 0.142445)]
    [InlineData(0, 0, 0.018731, 0)]
    public void TheExactAnalysisGivesTheRatesOfTheClosedForm(double mean, double sd, double claims, double rightClaims)
    {
        const int Studies = 100_000;
        var report = Simulate(Studies, mean, sd, (difference, _, _) => ExactProbabilityOfGain(difference));
        Check(claims, report.GetRate(probability => probability > SureEnough));
        Check(rightClaims, report.GetRate((probability, gain) => probability > SureEnough && gain > 0));

        // The two rates of the third case differ by less than the limit above, so count the wrong claims themselves.
        Check(claims - rightClaims, report.GetRate((probability, gain) => probability > SureEnough && gain <= 0));

        static void Check(double expected, SimulatedRate rate)
        {
            Assert.Equal(0, rate.Missing);
            Assert.Equal(expected, rate.Rate, 4 * Math.Sqrt(expected * (1 - expected) / Studies));
        }
    }

    // The probability from a fit has a random error, so its decision can differ from the exact one where the exact
    // probability is close to 0.975. Over 1,000 studies, the average error has a standard error of about 0.0003. A flat
    // prior would claim a gain in 80.1% of the studies with a gain of 0.5, and would raise the average by 0.0036.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0.5, 2000, 0.765944, 0.025)]
    [InlineData(0, 1000, 0.018731, 0.01)]
    public void TheFitsMakeTheDecisionsOfTheExactAnalysis(double gain, int studies, double claims, double different)
    {
        var report = Simulate(studies, gain, sd: 0, (difference, study, cancellationToken) =>
        {
            var model = new Model();
            var parameter = model.Parameter("gain", new Normal(0, PriorSd));
            model.Observe("difference", new Normal(parameter, Math.Sqrt(Variance)), [difference]);
            var fit = model.Sample(new NutsOptions(study.AnalysisSeed) { MaxDegreeOfParallelism = 1 },
                cancellationToken: cancellationToken);
            return (Fit: fit["gain"].Probability(value => value > 0), Exact: ExactProbabilityOfGain(difference));
        });

        var rate = report.GetRate(probability => probability.Fit > SureEnough);
        Assert.Equal(0, rate.Missing);
        Assert.Equal(claims, rate.Rate, 4 * Math.Sqrt(claims * (1 - claims) / studies));
        Assert.InRange(report.GetRate(probability =>
            probability.Fit > SureEnough != probability.Exact > SureEnough).Rate, 0, different);
        Assert.Equal(0, report.Outcomes.Average(outcome => outcome.Result.Fit - outcome.Result.Exact), 0.0015);
    }

    // If the priors say almost nothing, the 95% interval is that of a t test. The prior on the noise is flat on a log
    // scale, which is the one that gives the same interval.
    [Fact]
    [Trait("Tier", "Slow")]
    public void NarrowIntervalsAreAsCommonAsForATTest()
    {
        const int Studies = 500;
        const double Narrow = 0.74;
        var report = Assert.Single(StudySimulation.Run([Size], Studies, seed: 1704,
            generate: (size, random) => new SimulatedStudy<(double[] Usual, double[] Lesson)>(
                (NormalDistribution.Standard.Sample(size, random), new NormalDistribution(0.5, 1).Sample(size, random)), 0.5),
            analyze: (data, study, cancellationToken) =>
            {
                var model = new Model();
                var gain = model.Parameter("gain", new Normal(0, 100));
                var noise = model.Parameter("noise", new LogNormal(0, 100));
                var center = model.Parameter("center", new Normal(0, 100));
                model.Observe("usual", new Normal(center - (gain / 2), noise), data.Usual);
                model.Observe("lesson", new Normal(center + (gain / 2), noise), data.Lesson);
                var options = new NutsOptions(study.AnalysisSeed) { Warmup = 500, MaxDegreeOfParallelism = 1 };
                var draws = model.Sample(options, cancellationToken: cancellationToken)["gain"];
                var (lower, upper) = TTest.TwoSample<double, double>(data.Lesson, data.Usual, equalVariances: true)
                    .GetConfidenceInterval();
                return (Fit: draws.Quantile(0.975) - draws.Quantile(0.025), Exact: upper - lower);
            },
            cancellationToken: TestContext.Current.CancellationToken));

        var expected = PlannedTTest.TwoSample(1).GetProbabilityOfWidth(Size, Narrow);
        var rate = report.GetRate(width => width.Fit <= Narrow);
        Assert.Equal(0, rate.Missing);
        Assert.Equal(expected, rate.Rate, 4 * Math.Sqrt(expected * (1 - expected) / Studies));

        // The width of one fit has a random error of about 2%, so the average ratio of 500 has one of 0.09%.
        Assert.Equal(1, report.Outcomes.Average(outcome => outcome.Result.Fit / outcome.Result.Exact), 0.005);
    }

    // Each study is the observed difference between the averages, because it holds all that the scores say about the gain.
    private static StudySimulationReport<TResult> Simulate<TResult>(
        int studies, double mean, double sd, Func<double, StudyReplicate, CancellationToken, TResult> analyze) =>
        Assert.Single(StudySimulation.Run([Size], studies, seed: 1703,
            generate: (_, random) =>
            {
                var gain = mean + (sd * NormalDistribution.Standard.Sample(random));
                return new SimulatedStudy<double>(gain + (Math.Sqrt(Variance) * NormalDistribution.Standard.Sample(random)), gain);
            },
            analyze, cancellationToken: TestContext.Current.CancellationToken));

    // With a Normal(0, s²) prior and an estimate with variance v, the posterior is normal. Its mean is k times the
    // estimate and its variance is kv, where k = s² / (s² + v).
    private static double ExactProbabilityOfGain(double difference)
    {
        const double Weight = PriorSd * PriorSd / ((PriorSd * PriorSd) + Variance);
        return NormalDistribution.Standard.CumulativeProbability(Weight * difference / Math.Sqrt(Weight * Variance));
    }
}
