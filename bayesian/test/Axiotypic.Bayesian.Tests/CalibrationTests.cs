// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Modeling;
using static Axiotypic.Bayesian.CalibrationFixture;

namespace Axiotypic.Bayesian;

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
        var seed = Environment.GetEnvironmentVariable("CALIBRATION_SEED") is { Length: > 0 } text
            ? uint.Parse(text, CultureInfo.InvariantCulture)
            : Seed;
        var result = Run(family, Long, seed);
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

    private static Result Run(Family family, Settings settings, uint seed, Fault? fault = null)
    {
        var token = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Starting {family} with seed {seed}. {settings}.");
        var ranks = new int[settings.Datasets][];
        var divergences = 0;
        Parallel.For(0, settings.Datasets, new ParallelOptions { CancellationToken = token }, i =>
        {
            try
            {
                (ranks[i], var diverged) = Rank(family, settings, seed, i, fault ?? new(), token);
                Interlocked.Add(ref divergences, diverged);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The report below never appears, so record which dataset to repeat.
                output?.WriteLine($"{family} dataset {i} of seed {seed} failed. {e.GetType().Name}: {e.Message}");
                throw;
            }
        });

        var result = Summarize(family, settings, seed, ranks, divergences);
        output?.WriteLine(result.Report);
        return result;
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
