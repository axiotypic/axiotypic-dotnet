// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Calls that callers wrote before <see cref="GlmSpec"/> existed. They must still compile, with the same parameter names.</summary>
public sealed class ExistingCallTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DesignMatrix Line() => new DesignMatrixBuilder().Intercept().Continuous(name: "x", values: [0d, 1, 2, 3]).Build();

    [Fact]
    public void NamedArgumentsStillSelectTheSameMethods()
    {
        var design = Line();
        var exposure = Offset.LogExposure(exposure: [1d, 2, 1, 2]);
        var gaussian = new RegressionSpec(design: design, response: Response.Gaussian(values: [1d, 4, 4, 8]),
            link: Link.Identity, offset: Offset.Fixed(values: [0d, 1, 0, 1]));
        var binomial = new RegressionSpec(design: design, response: Response.Binomial(successes: [1, 2, 4, 4], trials: 5),
            link: Link.Logit);
        var poisson = new RegressionSpec(design: design, response: Response.Poisson(counts: [1, 5, 4, 12]), link: Link.Log,
            offset: exposure);
        var options = new CountFitOptions { MaxIterations = 50, Tolerance = 1e-9, RankTolerance = null };

        RegressionFit[] fits =
        [
            GeneralizedLinearModel.FitGaussian(spec: gaussian).GetFitOrThrow(),
            GeneralizedLinearModel.Fit(spec: gaussian, cancellationToken: Token).GetFitOrThrow(),
            GeneralizedLinearModel.FitBinomial(spec: binomial, maxIterations: 50, tolerance: 1e-9).GetFitOrThrow(),
            GeneralizedLinearModel.FitBinomial(spec: binomial, options: options, cancellationToken: Token).GetFitOrThrow(),
            GeneralizedLinearModel.FitPoisson(spec: poisson, maxIterations: 50, tolerance: 1e-9).GetFitOrThrow(),
            GeneralizedLinearModel.FitPoisson(spec: poisson, options: options, cancellationToken: Token).GetFitOrThrow(),
        ];
        for (var i = 0; i < fits.Length; i += 2)
        {
            Assert.Equal(fits[i].Coefficients.AsReadOnlySpan(), fits[i + 1].Coefficients.AsReadOnlySpan());
            Assert.Equal(fits[i].FittedValues, fits[i + 1].FittedValues);
        }

        Assert.Equal(poisson.PredictMean(fits[4].Coefficients), fits[4].PredictMean(rows: design, offset: exposure));
        Assert.Equal(2, GeneralizedLinearModel.FitEstimable(spec: binomial, rankTolerance: 1e-13).GetFitOrThrow().DesignRank.Rank);
    }

    [Fact]
    public void ASwitchOverEachClosedSetNeedsNoOtherArm()
    {
        // The compiler warns about a missing case, and this project treats a warning as an error.
        static string Name(Response response) => response switch
        {
            GaussianResponse => "gaussian",
            BinomialResponse => "binomial",
            PoissonResponse => "poisson",
        };
        static string Describe(FitResult<RegressionFit> result) => result switch
        {
            GaussianFit => "gaussian",
            BinomialFit => "binomial",
            PoissonFit => "poisson",
            MissingData or RankDeficient or Separated or NotConverged => "failure",
            null => "empty",
        };
        static string Outcome(ExtendedGlmResult result) => result switch
        {
            ExtendedGlmResult.Fitted fitted => Name(fitted.Fit.Specification.Response),
            ExtendedGlmResult.Failure => "failure",
        };
        var specs = new[]
        {
            new RegressionSpec(Line(), Response.Gaussian([1d, 4, 4, 8]), Link.Identity),
            new RegressionSpec(Line(), Response.Binomial([1, 2, 4, 4], 5), Link.Logit),
            new RegressionSpec(Line(), Response.Poisson([1, 5, 4, 12]), Link.Log),
        };
        foreach (var spec in specs)
        {
            Assert.Equal(Name(spec.Response), Describe(GeneralizedLinearModel.Fit(spec, Token)));
            Assert.Equal(Name(spec.Response), Outcome(Glm.Fit(GlmSpec.From(spec))));
        }

        // The values are part of saved files.
        Assert.Equal([0, 1, 2], new[] { Family.Gaussian, Family.Binomial, Family.Poisson }.Select(family => (int)family));
        Assert.Equal([0, 1, 2], Enum.GetValues<Link>().Select(link => (int)link));
        Assert.Equal(3, Enum.GetValues<Family>().Length);
    }
}
