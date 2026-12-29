// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class FitCancellationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void APreCanceledFitStopsBeforeSetup()
    {
        var canceled = new CancellationToken(canceled: true);
        var binomial = FitExamples.All["binomial"]().Specification;
        var poisson = FitExamples.All["poisson"]().Specification;
        var mixed = MixedFitExamples.All["binomial"]().Specification;

        Check(() => GeneralizedLinearModel.Fit(binomial, canceled));
        Check(() => GeneralizedLinearModel.FitBinomial(binomial, canceled));
        Check(() => GeneralizedLinearModel.FitBinomial(binomial, new CountFitOptions(), canceled));
        Check(() => GeneralizedLinearModel.FitPoisson(poisson, canceled, maxIterations: 1));
        Check(() => GeneralizedLinearModel.FitPoisson(poisson, new CountFitOptions(), canceled));
        Check(() => GeneralizedLinearMixedModel.Fit(mixed, canceled, method: MixedModelMethod.Laplace));
        Check(() => GeneralizedLinearMixedModel.Fit(mixed, new MixedFitOptions(), canceled));

        void Check(Action fit) =>
            Assert.Equal(canceled, Assert.Throws<OperationCanceledException>(fit).CancellationToken);
    }

    [Fact]
    public void APositionalDefaultStillSelectsTheOriginalIterationLimit()
    {
        var spec = FitExamples.All["poisson"]().Specification;
        Assert.Throws<ArgumentOutOfRangeException>("maxIterations",
            () => GeneralizedLinearModel.FitPoisson(spec, default, tolerance: 1e-9));
    }

    [Fact]
    public void AStopDuringCountBacktrackingPreventsTheNextTrial()
    {
        // The first full step overshoots and would have to be shortened.
        var x = new double[20];
        x[^1] = 1;
        var counts = Enumerable.Repeat(1, x.Length).ToArray();
        counts[^1] = 1000;
        var design = new DesignMatrixBuilder().Intercept().Continuous("last", x).Build();
        var spec = new RegressionSpec(design, Response.Poisson(counts), Link.Log);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var trials = 0;
        var cancellation = new FitCancellation(stop.Token, _ =>
        {
            trials++;
            stop.Cancel();
        });

        var error = Assert.Throws<OperationCanceledException>(() =>
            GeneralizedLinearModel.FitCore(spec, correct: true, cancellation: cancellation));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(1, trials);
    }

    [Theory]
    [InlineData("population")]
    [InlineData("objective")]
    [InlineData("mode")]
    public void AStopInsideAMixedFitPreventsAnyFurtherTrial(string stage)
    {
        var spec = MixedFitExamples.All["binomial"]().Specification;
        var target = stage switch
        {
            "population" => FitTrial.Count,
            "objective" => FitTrial.Objective,
            _ => FitTrial.Mode,
        };
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var started = new List<FitTrial>();
        var cancellation = new FitCancellation(stop.Token, trial =>
        {
            started.Add(trial);
            if (trial == target)
            {
                stop.Cancel();
            }
        });

        var error = Assert.Throws<OperationCanceledException>(() => GeneralizedLinearMixedModel.FitCore(spec,
            MixedModelMethod.Laplace, 300, 1e-6, MixedModelFactorization.Automatic, 25, null, cancellation));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(target, started[^1]);
        Assert.Single(started, trial => trial == target);
    }

    [Fact]
    public void ARealIterationLimitAndAnInvalidStartKeepTheirOutcomes()
    {
        var spec = FitExamples.All["poisson"]().Specification;
        var limited = GeneralizedLinearModel.FitPoisson(spec, cancellationToken: Token, maxIterations: 1);
        Assert.Equal(new NotConverged(1), limited.Value);

        // The initial log mean overflows on exponentiation. The optimizer cannot take a first step.
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var groups = GroupIndex.Create(Series.Create([0, 0, 1, 1], name: "group"), [0, 1]);
        var mixed = new RegressionSpec(design, Response.Poisson([1, 2, 3, 4]), Link.Log).WithVarying(groups, design);
        var start = design.Schema.BindCoefficients([1000d]);
        var expected = Reject(CancellationToken.None);
        Assert.Equal(0, expected.Iterations);
        Assert.Equal(expected, Reject(Token));

        NotConverged Reject(CancellationToken token)
        {
            var solver = new MixedModelSolver(mixed, MixedModelMethod.Laplace, 1,
                MixedModelFactorization.Automatic, new(token));
            return Assert.IsType<NotConverged>(solver.Fit(start, 300, 1e-6).Value);
        }
    }

    [Theory]
    [InlineData("poisson")]
    [InlineData("binomial")]
    public void CountFitsKeepTheirEstimatesAndRecords(string family)
    {
        var spec = FitExamples.All[family]().Specification;
        var options = new CountFitOptions { MaxIterations = 80, Tolerance = 1e-10 };
        var expected = GeneralizedLinearModel.Fit(spec, CancellationToken.None).GetFitOrThrow();
        Check(GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow());
        if (family == "poisson")
        {
            var recorded = GeneralizedLinearModel.FitPoisson(spec, options, Token);
            var reference = GeneralizedLinearModel.FitPoisson(spec, options, CancellationToken.None);
            Assert.Equal(Save(reference.Record), Save(recorded.Record));
            Compare(reference.GetFitOrThrow(), recorded.GetFitOrThrow());
            Check(GeneralizedLinearModel.FitPoisson(spec, Token).GetFitOrThrow());
        }
        else
        {
            var recorded = GeneralizedLinearModel.FitBinomial(spec, options, Token);
            var reference = GeneralizedLinearModel.FitBinomial(spec, options, CancellationToken.None);
            Assert.Equal(Save(reference.Record), Save(recorded.Record));
            Compare(reference.GetFitOrThrow(), recorded.GetFitOrThrow());
            Check(GeneralizedLinearModel.FitBinomial(spec, Token).GetFitOrThrow());
        }

        void Check(RegressionFit fit) => Compare(expected, fit);

        static void Compare(RegressionFit left, RegressionFit right)
        {
            Assert.Equal(left.Coefficients.AsReadOnlySpan(), right.Coefficients.AsReadOnlySpan());
            Assert.Equal(left.Iterations, right.Iterations);
            Assert.Equal(left.Deviance, right.Deviance);
            Assert.Equal(left.LogLikelihood, right.LogLikelihood);
        }
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("reml")]
    public void MixedFitsKeepTheirEstimatesAndBothRecords(string example)
    {
        var spec = MixedFitExamples.All[example]().Specification;
        var options = new MixedFitOptions { MaxIterations = 200 };
        var expected = GeneralizedLinearMixedModel.Fit(spec, options, CancellationToken.None);
        var recorded = GeneralizedLinearMixedModel.Fit(spec, options, Token);
        Assert.Equal(Save(expected.Record), Save(recorded.Record));
        var reference = expected.GetFitOrThrow();
        Check(recorded.GetFitOrThrow());
        Check(GeneralizedLinearMixedModel.Fit(spec, cancellationToken: Token, maxIterations: 200).GetFitOrThrow());

        void Check(MixedModelFit fit)
        {
            Assert.Equal(reference.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
            Assert.Equal(reference.Iterations, fit.Iterations);
            Assert.Equal(reference.ProjectedGradientNorm, fit.ProjectedGradientNorm);
            Assert.Equal(reference.LogLikelihood, fit.LogLikelihood);
        }
    }

    private static byte[] Save(FitRecord record)
    {
        using var file = new MemoryStream();
        record.Save(file);
        return file.ToArray();
    }
}
