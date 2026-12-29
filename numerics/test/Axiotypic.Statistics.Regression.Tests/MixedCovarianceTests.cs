// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks the two formulas for the covariance of the coefficients of counts.</summary>
public sealed class MixedCovarianceTests
{
    private const int Rows = 96;

    // The rows of ReferenceValues/mixed_models.R, which numbers rows and schools from 1.
    private static readonly double[] s_x = [.. Enumerable.Range(0, Rows).Select(i => new double[] { -2, -1, 0, 0, 1, 2 }[i % 6])];
    private static readonly double[] s_shift = [.. Enumerable.Range(1, Rows).Select(i => 0.15 * Math.Cos(i * 1.1))];
    private static readonly double[] s_school = [.. Enumerable.Range(0, Rows).Select(i => 0.5 * Math.Sin((i / 6 + 1) * 1.7))];
    private static readonly double[] s_flat = [.. Enumerable.Range(1, Rows).Select(i =>
        3 + 0.4 * s_x[i - 1] + 0.4 * Math.Sin(i * 2.3) + 0.2 * Math.Cos(i * 0.7) + s_shift[i - 1])];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Compares the default formula with second derivatives of the deviance of glmer, and the other with its usual one.</summary>
    internal static void CheckBothFormulas(ModelReference reference, MixedModelFit fit, double knownTolerance)
    {
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        // The script allows a tenth of this difference when it repeats the derivatives.
        reference.CheckMatrix("curvatureCovariance", fit.Covariance, 1e-7);

        var known = Fit(fit.Specification, new MixedFitOptions
        {
            Method = fit.Method,
            QuadratureOrder = fit.QuadratureOrder,
            Factorization = fit.Factorization,
            CovarianceMethod = MixedCovarianceMethod.KnownVariances,
        });
        Assert.Equal(MixedCovarianceMethod.KnownVariances, known.CovarianceMethod);
        reference.CheckMatrix("covariance", known.Covariance, knownTolerance);
    }

    [Fact]
    public void TheErrorsOfTheGuideMatchGlmer()
    {
        // Each of 25 people answers a hard question and then an easy one. The values come from lme4 2.1-0, with the second
        // derivatives of its deviance from numDeriv.
        int[] hard = [.. Enumerable.Repeat(0, 14), .. Enumerable.Repeat(1, 11)];
        int[] easy = [.. Enumerable.Repeat(0, 5), .. Enumerable.Repeat(1, 9), .. Enumerable.Repeat(0, 2), .. Enumerable.Repeat(1, 9)];
        int[] people = [.. Enumerable.Range(1, 25)];
        var answer = Series.Create([.. hard, .. easy], name: "answer");
        var isEasy = Series.Create([.. Enumerable.Repeat(0d, 25), .. Enumerable.Repeat(1d, 25)], name: "easy");
        var who = Series.Create([.. people, .. people], name: "person", categories: new CategorySet<int>(people));
        var answers = Bernoulli(answer).On(Intercept + isEasy + Varying(Intercept, who));
        var options = new MixedFitOptions { Method = MixedModelMethod.AdaptiveQuadrature };
        Check(Fit(answers, options), 0.5201576, 0.7817365);
        Check(Fit(answers, options with { CovarianceMethod = MixedCovarianceMethod.KnownVariances }), 0.4853929, 0.6433654);

        static void Check(MixedModelFit fit, double intercept, double difference)
        {
            Assert.Equal(1.504080, fit.Coefficients[1], 1e-5);
            Assert.Equal(intercept, Math.Sqrt(fit.Covariance[0, 0]), 1e-5);
            Assert.Equal(difference, Math.Sqrt(fit.Covariance[1, 1]), 1e-5);
        }
    }

    [Theory]
    [InlineData("binomialCorrelationOne", MixedModelFactorization.Dense)]
    [InlineData("binomialCorrelationOne", MixedModelFactorization.Sparse)]
    [InlineData("poissonNoSlopeVariance", MixedModelFactorization.Dense)]
    [InlineData("poissonNoSlopeVariance", MixedModelFactorization.Sparse)]
    public void ASingularFitMatchesGlmerWithTheZeroFactorHeld(string name, MixedModelFactorization factorization)
    {
        var reference = ModelReference.Mixed(name);
        var spec = name == "binomialCorrelationOne" ? Tied(s_x, reversed: false) : new RegressionSpec(Line(s_x),
            Response.Poisson([.. s_flat.Select((value, i) => (int)Math.Round(Math.Exp(value + s_school[i] - 1.8)))]), Link.Log,
            Offset.Fixed(s_shift)).WithVarying(Schools(), Line(s_x), Covariance.Diagonal);
        var fit = Fit(spec, new MixedFitOptions { Factorization = factorization, Tolerance = 1e-9 });
        Assert.True(fit.IsSingular);
        reference.Check("logLikelihood", fit.LogLikelihood, 5e-7);
        reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), 1e-6);
        reference.CheckMatrix("groupCovariance", fit.Varying[0].Covariance, 1e-5);
        CheckBothFormulas(reference, fit, 1e-6);
    }

    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(1, 3, false)]
    [InlineData(1, -200, true)]
    [InlineData(1e6, 0, false)]
    [InlineData(1e-6, 0, true)]
    public void TheErrorOfASlopeDoesNotDependOnTheColumnsOfASingularFit(double unit, double origin, bool reversed)
    {
        // The slope and the intercept of a school have a correlation of one. The free factors differ with the order of the
        // columns and with the origin of x, but the model is the same.
        var options = new MixedFitOptions { Tolerance = 1e-9 };
        var expected = Fit(Tied(s_x, reversed: false), options);
        var fit = Fit(Tied([.. s_x.Select(x => unit * (x - origin))], reversed), options);
        Assert.Equal((true, true), (expected.IsSingular, fit.IsSingular));
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        var slope = reversed ? 0 : 1;
        Assert.Equal(1, unit * Math.Sqrt(fit.Covariance[slope, slope] / expected.Covariance[1, 1]), 1e-6);

        // The formula with known variances gives an error that is smaller by 0.2%, so this is not a test of that one.
        var known = Fit(Tied(s_x, reversed: false), options with { CovarianceMethod = MixedCovarianceMethod.KnownVariances });
        Assert.InRange(Math.Sqrt(known.Covariance[1, 1] / expected.Covariance[1, 1]), 0.99, 0.999);
    }

    [Theory]
    [InlineData(MixedModelMethod.Laplace)]
    [InlineData(MixedModelMethod.AdaptiveQuadrature)]
    public void WithoutVarianceTheErrorsAreThoseOfAFitWithoutGroups(MixedModelMethod method)
    {
        // Every group has the same answers, so the estimate of the variance is zero.
        double[] x = [.. Enumerable.Range(0, 40).Select(i => (double)(i % 4))];
        int[] y = [.. Enumerable.Range(0, 40).Select(i => i % 4 is 1 or 3 ? 1 : 0)];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(y), Link.Logit);
        var expected = GeneralizedLinearModel.FitBinomial(spec, Token, tolerance: 1e-12).GetFitOrThrow();
        var fit = Fit(spec.WithVarying(Groups([.. Enumerable.Range(0, 40).Select(i => i / 4)]),
            new DesignMatrixBuilder(40).Intercept().Build()), new MixedFitOptions { Method = method, Tolerance = 1e-9 });
        Assert.Equal((true, MixedCovarianceMethod.Curvature), (fit.IsSingular, fit.CovarianceMethod));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(1, Math.Sqrt(fit.Covariance[i, i] / expected.Covariance[i, i]), 1e-6);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void WithTwoAnswersPerPersonAnIntervalHoldsTheSlopeAsOftenAsItShould()
    {
        // Two yes-or-no answers per person, at x = 0 and x = 1. The true slope is 1 and the intercepts have a deviation of 2.
        // The formula with known variances holds the slope in about 91% of the cases.
        const int Cases = 1000;
        const int People = 100;
        double[] x = [.. Enumerable.Range(0, 2 * People).Select(i => i % 2.0)];
        var design = Line(x);
        var people = Groups([.. Enumerable.Range(0, 2 * People).Select(i => i / 2)]);
        var intercept = new DesignMatrixBuilder(2 * People).Intercept().Build();
        var share = CoverageSimulation.Run(Cases, 1, random =>
        {
            var effects = Enumerable.Range(0, People).Select(_ => 2 * CoverageSimulation.Normal(random)).ToArray();
            int[] y = [.. x.Select((value, i) => random.NextDouble() < 1 / (1 + Math.Exp(-value - effects[i / 2])) ? 1 : 0)];
            var fit = GeneralizedLinearMixedModel.Fit(new RegressionSpec(design, Response.Bernoulli(y), Link.Logit)
                .WithVarying(people, intercept), Token, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 9).GetFitOrThrow();
            var margin = 1.96 * Math.Sqrt(fit.Covariance[1, 1]);
            return [(fit.Coefficients[1] - 1 - margin, fit.Coefficients[1] - 1 + margin)];
        })[0];

        // Four standard errors of a share of 95%.
        Assert.Equal(0.95, share, 4 * Math.Sqrt(0.95 * 0.05 / Cases));
    }

    [Fact]
    public void OneAnswerPerPersonFallsBackToKnownVariances()
    {
        // The chance of a yes is the same for many pairs of an intercept and a variance, so the likelihood is flat along a line
        // and has no usable second derivatives.
        int[] y = [.. Enumerable.Range(0, 60).Select(i => i % 3 == 0 ? 1 : 0)];
        var design = new DesignMatrixBuilder(60).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(y), Link.Logit).WithVarying(Groups([.. Enumerable.Range(0, 60)]), design);
        var solver = new MixedModelSolver(spec, MixedModelMethod.AdaptiveQuadrature, 60, MixedModelFactorization.Automatic, new(Token));
        var start = design.Schema.BindCoefficients([-0.8]);
        var fit = solver.Fit(start, 300, 1e-6, curvature: true).GetFitOrThrow();
        Assert.False(fit.IsSingular);
        Assert.Equal(MixedCovarianceMethod.KnownVariances, fit.CovarianceMethod);
        Assert.InRange(fit.Covariance[0, 0], 0.01, 1);
        Assert.Contains("takes the estimated variances of the groups as known", fit.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("poisson")]
    [InlineData("quadrature")]
    public void TheFormulaChangesNothingButTheCovariance(string example)
    {
        var observed = MixedFitExamples.All[example]();
        var options = new MixedFitOptions { Method = observed.Method, QuadratureOrder = observed.QuadratureOrder };
        var known = Fit(observed.Specification, options with { CovarianceMethod = MixedCovarianceMethod.KnownVariances });
        var curved = Fit(observed.Specification, options with { CovarianceMethod = MixedCovarianceMethod.Curvature });
        Assert.Equal((MixedCovarianceMethod.KnownVariances, MixedCovarianceMethod.Curvature), (known.CovarianceMethod, curved.CovarianceMethod));
        Assert.Equal(observed.Covariance[1, 1], curved.Covariance[1, 1]);
        Assert.NotEqual(known.Covariance[1, 1], curved.Covariance[1, 1]);

        Assert.Equal(known.Coefficients.AsReadOnlySpan(), curved.Coefficients.AsReadOnlySpan());
        Assert.Equal((known.LogLikelihood, known.Iterations, known.ProjectedGradientNorm, known.IsSingular),
            (curved.LogLikelihood, curved.Iterations, curved.ProjectedGradientNorm, curved.IsSingular));
        Assert.Equal(known.FittedValues, curved.FittedValues);
        foreach (var (left, right) in known.Varying.Zip(curved.Varying))
        {
            Assert.Equal(Values(left.Covariance), Values(right.Covariance));
            Assert.Equal(Values(left.Modes), Values(right.Modes));
        }

        static double[] Values(ReadOnlyTensorSpan<double> matrix)
        {
            var values = new double[(int)matrix.FlattenedLength];
            matrix.FlattenTo(values);
            return values;
        }
    }

    [Fact]
    public void AGaussianFitKeepsKnownVariances()
    {
        var spec = MixedFitExamples.Balanced().Specification;
        Assert.Equal(MixedCovarianceMethod.KnownVariances, GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow().CovarianceMethod);
        var curvature = new MixedFitOptions { CovarianceMethod = MixedCovarianceMethod.Curvature };
        Assert.Throws<ArgumentException>("covarianceMethod", () => GeneralizedLinearMixedModel.Fit(spec, curvature, Token));
        foreach (var invalid in new[] { -1, 3 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("covarianceMethod", () => GeneralizedLinearMixedModel.Fit(
                MixedFitExamples.All["binomial"]().Specification,
                new MixedFitOptions { CovarianceMethod = (MixedCovarianceMethod)invalid }, Token));
        }
    }

    [Fact]
    public void ABootstrapRefitLeavesOutTheSecondDerivatives()
    {
        var spec = MixedFitExamples.All["poisson"]().Specification;
        var fit = Fit(spec, new MixedFitOptions());
        var refits = BootstrapRefits.Resolve(fit, RefitPolicy.InheritObserved, options: null, replicates: 1);
        Assert.Equal(MixedCovarianceMethod.Automatic, refits.Mixed!.CovarianceMethod);
        Assert.Equal(MixedCovarianceMethod.Curvature, fit.CovarianceMethod);
        Assert.Equal(MixedCovarianceMethod.KnownVariances, refits.FitMixed(spec, index: null, Token).GetFitOrThrow().CovarianceMethod);
    }

    [Fact]
    public void AStopDuringTheSecondDerivativesPreventsAnyFurtherTrial()
    {
        var spec = MixedFitExamples.All["binomial"]().Specification;
        var search = Trials(spec, MixedCovarianceMethod.KnownVariances).Started;

        // One model has two coefficients and three factors, each with a step up and a step down.
        Assert.Equal((search + 10, false), Trials(spec, MixedCovarianceMethod.Curvature));
        Assert.Equal((search + 1, true), Trials(spec, MixedCovarianceMethod.Curvature, stopAt: search + 1));
        Assert.Equal((search + 10, true), Trials(spec, MixedCovarianceMethod.Curvature, stopAt: search + 10));
    }

    [Fact]
    public void AFactorWithoutVarianceIsHeld()
    {
        // The likelihood is the same for both signs of the factor, so it says nothing about the coefficients. With a correlation
        // of one, two of the three factors are free.
        var tied = Tied(s_x, reversed: false);
        Assert.Equal(Trials(tied, MixedCovarianceMethod.KnownVariances).Started + 8, Trials(tied, MixedCovarianceMethod.Curvature).Started);

        // Without any variance, only the two coefficients are free.
        var equal = new RegressionSpec(Line(s_x), Response.Binomial([.. s_x.Select(x => (int)(10 + 2 * x))], 20), Link.Logit)
            .WithVarying(Schools(), Line(s_x));
        Assert.Equal(Trials(equal, MixedCovarianceMethod.KnownVariances).Started + 4, Trials(equal, MixedCovarianceMethod.Curvature).Started);
    }

    // Counts the evaluations of the likelihood, and stops at one of them.
    private static (int Started, bool Stopped) Trials(RegressionSpec spec, MixedCovarianceMethod method, int stopAt = int.MaxValue)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var started = 0;
        var cancellation = new FitCancellation(stop.Token, trial =>
        {
            if (trial == FitTrial.Objective && ++started == stopAt)
            {
                stop.Cancel();
            }
        });
        try
        {
            GeneralizedLinearMixedModel.FitCore(spec, MixedModelMethod.Laplace, 300, 1e-6, MixedModelFactorization.Automatic, 25,
                null, cancellation, method).GetFitOrThrow();
            return (started, false);
        }
        catch (OperationCanceledException error) when (error.CancellationToken == stop.Token)
        {
            return (started, true);
        }
    }

    // Each school changes the intercept and the slope of x by the same share, so they have a correlation of one.
    private static RegressionSpec Tied(double[] x, bool reversed)
    {
        int[] hits = [.. s_flat.Select((value, i) => (int)Math.Round(20 / (1 + Math.Exp(3.3 - value - s_school[i] * (1 + 0.6 * s_x[i])))))];
        var design = Line(x, reversed);
        return new RegressionSpec(design, Response.Binomial(hits, 20), Link.Logit, Offset.Fixed(s_shift)).WithVarying(Schools(), design);
    }

    private static DesignMatrix Line(double[] x, bool reversed = false) => reversed
        ? new DesignMatrixBuilder().Continuous("x", x).Continuous("one", [.. x.Select(_ => 1.0)]).Build()
        : new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

    private static GroupIndex<int> Schools() => Groups([.. Enumerable.Range(0, Rows).Select(i => i / 6)]);

    private static GroupIndex<int> Groups(int[] keys) => GroupIndex.Create(Series.Create(keys, name: "group"), [.. keys.Distinct()]);

    private static MixedModelFit Fit(RegressionSpec spec, MixedFitOptions options) =>
        GeneralizedLinearMixedModel.Fit(spec, options, Token).GetFitOrThrow();
}
