// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>A model without weights is an ordinary one, and weights of one change nothing.</summary>
public sealed class GlmDelegationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Examples => [.. FitExamples.All.Keys];

    private static byte[] Save(RegressionFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        return stream.ToArray();
    }

    private static DesignMatrix Line(params double[] x) =>
        new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

    [Theory]
    [MemberData(nameof(Examples))]
    public void WithoutWeightsEveryNumberIsThatOfTheOrdinaryFit(string name)
    {
        var expected = FitExamples.All[name]();
        var fit = Glm.Fit(GlmSpec.From(expected.Specification)).GetFitOrThrow();
        Assert.IsType(expected.GetType(), fit.Ordinary, exactMatch: true);

        // A saved file has the coefficients, covariance, deviance, likelihood and solver state to the last bit.
        var file = Save(expected);
        Assert.Equal(file, Save(fit.Ordinary!));
        using var stream = new MemoryStream(file);
        Assert.Equal(file, Save(GeneralizedLinearModel.Load<RegressionFit>(stream)));

        Assert.Equal(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Assert.Equal(expected.FittedValues, fit.FittedValues);
        Assert.Equal(expected.Residuals, fit.Residuals);
        Assert.Equal(expected.Deviance, fit.Deviance);
        Assert.Equal(expected.LogLikelihood, fit.LogLikelihood);
        Assert.Equal((expected.Rank, expected.Iterations), (fit.Rank, fit.Iterations));
        Assert.Equal((expected.ObservationCount, expected.DegreesOfFreedom), (fit.ObservationCount, fit.DegreesOfFreedom));
        Assert.Same(expected.Schema, fit.Schema);
        var spec = expected.Specification;
        Assert.Equal(expected.PredictMean(spec.Design, spec.Offset), fit.PredictMean(spec.Design, spec.Offset));
        if (expected is GaussianFit { HasResidualVariance: false })
        {
            Assert.Null(fit.Dispersion);
            Assert.Throws<InvalidOperationException>(() => fit.Covariance.Rank);
            return;
        }

        Assert.Equal(expected is GaussianFit gaussian ? gaussian.ResidualVariance : 1, fit.Dispersion);
        for (var i = 0; i < fit.Rank; i++)
        {
            for (var j = 0; j < fit.Rank; j++)
            {
                Assert.Equal(expected.Covariance[i, j], fit.Covariance[i, j]);
            }
        }
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("binomial offset")]
    [InlineData("poisson")]
    public void WeightsOfOneRepeatACountFitToTheLastBit(string name)
    {
        var expected = FitExamples.All[name]();
        var spec = expected.Specification;
        var ones = Enumerable.Repeat(1, spec.Design.RowCount).ToArray();
        foreach (var weights in new[] { ObservationWeights.Frequency(ones), ObservationWeights.Precision<int>(ones) })
        {
            var fit = Glm.Fit(GlmSpec.From(spec, weights)).GetFitOrThrow();
            Assert.Null(fit.Ordinary);
            Assert.Equal(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
            // An ordinary fit predicts its means from the rounded coefficients. This one takes them from the solver.
            Near(expected.FittedValues, fit.FittedValues);
            Near(expected.Residuals, fit.Residuals);
            Assert.Equal((expected.Deviance, expected.Iterations), (fit.Deviance, fit.Iterations));
            Assert.Equal(weights.Precisions.IsEmpty ? expected.LogLikelihood : null, fit.LogLikelihood);
            for (var i = 0; i < fit.Rank; i++)
            {
                Assert.Equal(expected.Covariance[i, i], fit.Covariance[i, i]);
            }
        }
    }

    [Theory]
    [InlineData("gaussian")] // An offset, a scaled predictor and categories.
    [InlineData("no intercept")] // A centered and scaled predictor.
    [InlineData("large origins")] // Years near 2005 and a response near a million.
    [InlineData("intercept")]
    public void WeightsOfOneRepeatAGaussianFit(string name)
    {
        // The two solvers differ, so the last bits can too.
        var expected = FitExamples.All[name]();
        var spec = expected.Specification;
        var ones = Enumerable.Repeat(1, spec.Design.RowCount).ToArray();
        foreach (var weights in new[] { ObservationWeights.Frequency(ones), ObservationWeights.Precision<int>(ones) })
        {
            var fit = Glm.Fit(GlmSpec.From(spec, weights)).GetFitOrThrow();
            NearSummary(expected, fit);
            Near(expected.FittedValues, fit.FittedValues);
            Near(expected.Residuals, fit.Residuals);
            Near(expected.PredictMean(spec.Design, spec.Offset), fit.PredictMean(spec.Design, spec.Offset));
        }
    }

    [Fact]
    public void ComparisonsWithOtherFitsOfTheSameDataStillWork()
    {
        var spec = new RegressionSpec(Line(0, 1, 2, 3), Response.Binomial([2, 3, 6, 8], 10), Link.Logit);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(spec.Design.Schema.Term("x")), Token).GetFitOrThrow();
        var full = GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow();
        var delegated = Glm.Fit(GlmSpec.From(spec)).GetFitOrThrow().Ordinary!;
        Assert.Equal(LikelihoodRatioTest.Compare(reduced, full), LikelihoodRatioTest.Compare(reduced, delegated));
    }

    [Fact]
    public void OptionsReachEachSolver()
    {
        var spec = new RegressionSpec(Line(0, 1, 2, 3), Response.Poisson([1, 9, 4, 30]), Link.Log);
        var options = new CountFitOptions { MaxIterations = 40, Tolerance = 1e-6 };
        var delegated = Glm.Fit(GlmSpec.From(spec), options, Token).GetFitOrThrow();
        Assert.Same(options, delegated.Ordinary!.Record!.Count);

        var expected = GeneralizedLinearModel.FitPoisson(spec, options, Token).GetFitOrThrow();
        var ones = ObservationWeights.Frequency([1, 1, 1, 1]);
        var weighted = Glm.Fit(GlmSpec.From(spec, ones), options, Token).GetFitOrThrow();
        Assert.Equal(expected.Coefficients.AsReadOnlySpan(), delegated.Coefficients.AsReadOnlySpan());
        Assert.Equal(expected.Coefficients.AsReadOnlySpan(), weighted.Coefficients.AsReadOnlySpan());
        Assert.True(expected.Iterations < GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow().Iterations);
        Assert.Equal((expected.Iterations, expected.Iterations), (delegated.Iterations, weighted.Iterations));
    }

    [Fact]
    public void AFailureIsTheSameWithAndWithoutWeightsOfOne()
    {
        var x = Series.Create([0, double.NaN, 2, 3], name: "x");
        var missing = new DesignMatrixBuilder().Intercept().Continuous(x).Build();
        var repeated = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3]).Continuous("twice", [0d, 2, 4, 6])
            .Build();
        var wide = new DesignMatrixBuilder().Continuous("a", [1d, 0, 0, 0]).Continuous("b", [0d, 1, 0, 0])
            .Continuous("c", [0d, 0, 1, 0]).Continuous("d", [0d, 0, 0, 1]).Continuous("e", [1d, 2, 4, 8]).Build();
        var gaussian = Response.Gaussian([1d, 2, 4, 5]);
        var events = Response.Poisson([1, 9, 4, 30]);
        var cases = new (RegressionSpec Spec, CountFitOptions? Options, ExtendedGlmError Error)[]
        {
            (new(missing, gaussian, Link.Identity), null, ExtendedGlmError.MissingData),
            (new(missing, events, Link.Log), null, ExtendedGlmError.MissingData),
            (new(repeated, gaussian, Link.Identity), null, ExtendedGlmError.RankDeficient),
            (new(repeated, events, Link.Log), null, ExtendedGlmError.RankDeficient),
            (new(wide, gaussian, Link.Identity), null, ExtendedGlmError.RankDeficient),
            (new(wide, events, Link.Log), null, ExtendedGlmError.RankDeficient),
            (new(Line(0, 1, 2, 3), events, Link.Log), new() { RankTolerance = 0.9 }, ExtendedGlmError.RankDeficient),
            (new(Line(0, 1, 2, 3), Response.Bernoulli([0, 0, 1, 1]), Link.Logit), null, ExtendedGlmError.Separated),
            (new(Line(0, 0, 1, 1), Response.Poisson([1, 2, 0, 0]), Link.Log), null, ExtendedGlmError.Separated),
            (new(Line(0, 1, 2, 3), events, Link.Log), new() { MaxIterations = 1 }, ExtendedGlmError.NotConverged),
        };
        var ones = ObservationWeights.Frequency([1, 1, 1, 1]);
        foreach (var (spec, options, error) in cases)
        {
            var expected = options is null ? GeneralizedLinearModel.Fit(spec, Token)
                : GeneralizedLinearModel.FitPoisson(spec, options, Token).Result.Then<RegressionFit>(static fit => fit);
            foreach (var glm in new[] { GlmSpec.From(spec), GlmSpec.From(spec, ones) })
            {
                var result = options is null ? Glm.Fit(glm) : Glm.Fit(glm, options, Token);
                var failure = Assert.IsType<ExtendedGlmResult.Failure>(result);
                Assert.Same(glm, failure.Specification);
                Assert.Equal(error, failure.Error);
                Assert.Equal(expected.FailureReason, failure.ToString());
                Assert.Equal(spec.Missing, failure.Missing);
                Assert.Equal((expected.Value as RankDeficient)?.AliasedColumn, failure.AliasedColumn);
                Assert.Equal((expected.Value as Separated)?.Iterations ?? (expected.Value as NotConverged)?.Iterations,
                    failure.Iterations);
                var thrown = Assert.Throws<InvalidOperationException>(() => result.GetFitOrThrow());
                Assert.Equal(expected.FailureReason, thrown.Message);
            }
        }
    }
}
