// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;
using static Axiotypic.Statistics.Bayesian.OutcomeCalibrationFixture;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CalibrationTests
{
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void TheHierarchicalModelIsCalibrated(Family family)
    {
        var result = Run(family, Short, Seed);
        Assert.True(result.Passes, result.Report);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData((int)Outcome.NegativeBinomial)]
    [InlineData((int)Outcome.StudentT)]
    [InlineData((int)Outcome.MultivariateNormal)]
    public void AModelOfOtherDataIsCalibrated(int outcome)
    {
        var result = Run((Outcome)outcome, Short, Seed);
        Assert.True(result.Passes, result.Report);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void UnorderedAnswersAreCalibratedOnlyWithTheRightLabels(bool swapped)
    {
        var token = TestContext.Current.CancellationToken;
        var (ranks, divergences) = Repeat("Categorical", Short, Seed,
            i => CategoricalCalibrationFixture.Rank(Short, Seed, i, swapped, token));
        var result = Write(Summarize("Categorical", CategoricalCalibrationFixture.Quantities, Short, Seed, ranks, divergences));
        Assert.True(swapped ? result.Rejects("school minus clinic") : result.Passes, result.Report);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AModelOfOrderedAnswersIsCalibrated()
    {
        var result = RunOrdered(Short, Seed);
        Assert.True(result.Passes, result.Report);
    }

    // The thresholds keep their places when the predictor has the wrong sign, but the slope does not.
    [Fact]
    [Trait("Tier", "Slow")]
    public void OrderedAnswersWithTheWrongSignFail()
    {
        var result = RunOrdered(Short, Seed, reversed: true);
        Assert.True(result.Rejects("slope"), result.Report);
    }

    // Poisson counts vary less than these, so the fit is too sure of the intercept.
    // Normal values have no heavy tails, so the fit takes them for a larger scale.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData((int)Outcome.NegativeBinomial, "intercept")]
    [InlineData((int)Outcome.StudentT, "scale")]
    public void ASimplerDistributionFails(int outcome, string quantity)
    {
        var result = Run((Outcome)outcome, Short, Seed, simpler: true);
        Assert.True(result.Rejects(quantity), result.Report);
    }

    // Each column alone is still right, and a correlation that no data inform keeps its prior. Both are calibrated, so
    // only the log likelihood shows that the fit ignores the correlation.
    [Fact]
    [Trait("Tier", "Slow")]
    public void OnlyTheLogLikelihoodRevealsAnIgnoredCorrelation()
    {
        var result = Run(Outcome.MultivariateNormal, Short, Seed, simpler: true);
        foreach (var quantity in result.Quantities)
        {
            Assert.True(result.Rejects(quantity) == (quantity == "log likelihood"), result.Report);
        }
    }

    // This error widens the posterior without moving its center, so a check of the average rank would miss it.
    // Rounding differs between platforms and changes the chains. With 500 datasets that alone could hide the error.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AnOmittedCorrelationJacobianFails()
    {
        var result = Run(Family.Gaussian, Short with { Datasets = 1000 }, Seed, new(OmittedJacobian: Correlation));
        Assert.True(result.Rejects("correlation"), result.Report);
    }

    // As a group scale nears zero the likelihood levels off, so without the Jacobian the density has no finite
    // integral. The chains drift until the scale rounds to zero, and the library then refuses to return the draws.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("group.intercept.scale")]
    [InlineData("group.slope.scale")]
    public void AnOmittedGroupScaleJacobianStopsTheRun(string parameter)
    {
        var error = Assert.Throws<AggregateException>(() =>
            Run(Family.Gaussian, Short, Seed, new(OmittedJacobian: parameter)));
        Assert.Contains(error.Flatten().InnerExceptions, e =>
            e is ArithmeticException && e.Message.Contains($"Invalid '{parameter}'", StringComparison.Ordinal));
    }

    // The scheduled workflow sets a new seed for each run. To repeat a failure, set the seed that its report gives.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void TheHierarchicalModelIsCalibratedInALongRun(Family family)
    {
        var result = Run(family, Long, LongRunSeed());
        Assert.True(result.Passes, result.Report);
    }

    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData((int)Outcome.NegativeBinomial)]
    [InlineData((int)Outcome.StudentT)]
    [InlineData((int)Outcome.MultivariateNormal)]
    public void AModelOfOtherDataIsCalibratedInALongRun(int outcome)
    {
        var result = Run((Outcome)outcome, Long, LongRunSeed());
        Assert.True(result.Passes, result.Report);
    }

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void AModelOfOrderedAnswersIsCalibratedInALongRun()
    {
        var result = RunOrdered(Long, LongRunSeed());
        Assert.True(result.Passes, result.Report);
    }

    // The data say more about this scale than about the others, so its Jacobian matters less and needs more datasets.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void AnOmittedResidualScaleJacobianFailsInALongRun()
    {
        var result = Run(Family.Gaussian, Short with { Datasets = 3000 }, Seed, new(OmittedJacobian: "sigma"));
        Assert.True(result.Rejects("residual scale"), result.Report);
    }

    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void AnOmittedCorrelationJacobianFailsWithCounts(Family family)
    {
        var result = Run(family, Short with { Datasets = 1000 }, Seed, new(OmittedJacobian: Correlation));
        Assert.True(result.Rejects("correlation"), result.Report);
    }

    // An error in the likelihood alone. The fit reads every trial count or exposure as one more than it is.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void WrongTrialsOrExposuresFail(Family family)
    {
        var result = Run(family, Short, Seed, new(ExtraSize: 1));
        Assert.True(result.Rejects("population intercept"), result.Report);
    }

    // The prior is a calibrated answer for every parameter, so only the log likelihood shows that the data are unused.
    // See Modrák et al., doi:10.1214/23-BA1404.
    [Theory(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void OnlyTheLogLikelihoodRevealsAModelThatIgnoresItsData(Family family)
    {
        var result = Run(family, Short, Seed, new(IgnoresData: true));
        foreach (var quantity in result.Quantities)
        {
            Assert.True(result.Rejects(quantity) == (quantity == "log likelihood"), result.Report);
        }
    }

    private static uint LongRunSeed()
    {
        return Environment.GetEnvironmentVariable("CALIBRATION_SEED") is { Length: > 0 } text
            ? uint.Parse(text, CultureInfo.InvariantCulture)
            : Seed;
    }

    private static Result Run(Family family, Settings settings, uint seed, Fault? fault = null)
    {
        var token = TestContext.Current.CancellationToken;
        var (ranks, divergences) = Repeat(family.ToString(), settings, seed,
            i => Rank(family, settings, seed, i, fault ?? new(), token));
        return Write(Summarize(family, settings, seed, ranks, divergences));
    }

    private static Result Run(Outcome outcome, Settings settings, uint seed, bool simpler = false)
    {
        var token = TestContext.Current.CancellationToken;
        var (ranks, divergences) = Repeat(outcome.ToString(), settings, seed,
            i => OutcomeCalibrationFixture.Rank(outcome, settings, seed, i, simpler, token));
        return Write(Summarize(outcome.ToString(), Quantities(outcome), settings, seed, ranks, divergences));
    }

    private static Result RunOrdered(Settings settings, uint seed, bool reversed = false)
    {
        var token = TestContext.Current.CancellationToken;
        var (ranks, divergences) = Repeat("OrderedAnswers", settings, seed,
            i => OrderedCalibrationFixture.Rank(settings, seed, i, reversed, token));
        return Write(Summarize("OrderedAnswers", OrderedCalibrationFixture.Quantities, settings, seed, ranks, divergences));
    }

    private static Result Write(Result result)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(result.Report);
        return result;
    }

    private static (int[][] Ranks, int Divergences) Repeat(string name, Settings settings, uint seed,
        Func<int, (int[] Ranks, int Divergences)> rank)
    {
        var token = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Starting {name} with seed {seed}. {settings}.");
        var ranks = new int[settings.Datasets][];
        var divergences = 0;
        Parallel.For(0, settings.Datasets, new ParallelOptions { CancellationToken = token }, i =>
        {
            try
            {
                (ranks[i], var diverged) = rank(i);
                Interlocked.Add(ref divergences, diverged);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The report below never appears, so record which dataset to repeat.
                output?.WriteLine($"{name} dataset {i} of seed {seed} failed. {e.GetType().Name}: {e.Message}");
                throw;
            }
        });

        return (ranks, divergences);
    }

    private static (int[] Ranks, int Divergences) Rank(Family family, Settings settings, uint seed, int index,
        Fault fault, CancellationToken token)
    {
        var problem = Generate(family, settings, seed, index, fault);
        var sample = NutsSampler.Sample(problem.Target, problem.Options, cancellationToken: token);
        var posterior = Posterior.From(sample, problem.Model, token);
        return (problem.Ranks(posterior), posterior.Divergences);
    }
}
