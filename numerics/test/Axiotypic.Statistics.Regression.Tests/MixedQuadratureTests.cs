// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Integration;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class MixedQuadratureTests
{
    private static readonly MixedModelFactorization[] s_factorizations =
        [MixedModelFactorization.Dense, MixedModelFactorization.Sparse];

    [Theory]
    [InlineData(Family.Binomial, 5, "binary5Nodes")]
    [InlineData(Family.Binomial, 25, "binary25Nodes")]
    [InlineData(Family.Poisson, 3, "poisson3Nodes")]
    [InlineData(Family.Poisson, 25, "poisson25Nodes")]
    public void OneEffectPerGroupMatchesGlmer(Family family, int order, string name)
    {
        // glmer has another search, and does not use the gradient.
        const double Tolerance = 2e-6;
        var reference = ModelReference.Mixed(name);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(Schools(family), order, factorization: factorization);
            Assert.Equal((MixedModelMethod.AdaptiveQuadrature, order, factorization), (fit.Method, fit.QuadratureOrder, fit.Factorization));
            Assert.Equal(1, fit.Dispersion);
            reference.Check("logLikelihood", fit.LogLikelihood, 5e-9);
            reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), Tolerance);
            MixedCovarianceTests.CheckBothFormulas(reference, fit, Tolerance);
            reference.CheckMatrix("groupCovariance", fit.Varying[0].Covariance, Tolerance);
            reference.CheckVector("firstGroupEffects", [fit.Varying[0].Modes[0, 0]], Tolerance);
            reference.CheckVector("firstGroupErrors", [fit.Varying[0].ModeErrors[0, 0]], Tolerance);
            reference.Check("firstFittedValue", fit.FittedValues[0], Tolerance);
            if (order == 25)
            {
                // R's integrate evaluated the likelihood of each group.
                reference.Check("integratedLogLikelihood", fit.LogLikelihood, 5e-9);
            }
        }
    }

    [Theory]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void OneNodeIsTheLaplaceApproximation(Family family)
    {
        var laplace = GeneralizedLinearMixedModel.Fit(Schools(family), MixedModelMethod.Laplace, tolerance: 1e-9).GetFitOrThrow();
        var fit = Fit(Schools(family), 1);
        Assert.Equal((MixedModelMethod.Laplace, 1), (laplace.Method, laplace.QuadratureOrder));
        Assert.Equal((MixedModelMethod.AdaptiveQuadrature, 1), (fit.Method, fit.QuadratureOrder));
        Assert.Equal(laplace.Iterations, fit.Iterations);
        Assert.Equal(laplace.ProjectedGradientNorm, fit.ProjectedGradientNorm);
        Assert.Equal(laplace.LogLikelihood, fit.LogLikelihood);
        Assert.Equal(laplace.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Assert.Equal(laplace.Varying[0].Covariance[0, 0], fit.Varying[0].Covariance[0, 0]);
        Assert.Equal(laplace.CovarianceMemory.Span, fit.CovarianceMemory.Span);
    }

    [Theory]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void LargeCountsKeepTheCorrectionToLaplace(Family family)
    {
        // One row per group, at its own mean. At the two nodes ±h, h = 1 / sqrt(1 + weight), the quadratic
        // part cancels. For Poisson, the next terms of the loss are ±n h³/6 and n h⁴/24. Averaging the
        // exponentials gives a correction of n h⁴/24 - n² h⁶/72. For binomial the loss includes n log cosh(h/2),
        // with fourth term -n h⁴/192. In both cases the omitted terms are of order 1/n².
        const int N = 100_000_000;
        var poisson = family == Family.Poisson;
        Response response = poisson ? Response.Poisson([N, N]) : Response.Binomial([N / 2, N / 2], N);
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, response, poisson ? Link.Log : Link.Logit).WithVarying(Groups([1, 2]), design);
        var mixed = new MixedDesign(spec);
        mixed.Update([1]);
        var quadrature = new GroupQuadrature(response, mixed, 2);
        var center = poisson ? Math.Log(N) : 0;
        var weight = poisson ? N : N / 4;
        var correction = quadrature.Correct([center, center], [0, 0], [weight, weight]);
        var expected = (poisson ? 1.0 / 36 : -1.0 / 12) / N;
        Assert.Equal(expected, correction / 2, 5e-11);
    }

    [Theory]
    [InlineData(Family.Binomial, 0)]
    [InlineData(Family.Binomial, 5_000_000)]
    [InlineData(Family.Poisson, 0)]
    [InlineData(Family.Poisson, 10_000_000)]
    public void RedistributingCountsWithinAGroupLeavesTheCorrectionUnchanged(Family family, int transfer)
    {
        // Both rows have the same predictor and loading. Moving successes or events between them
        // changes the log likelihood by a constant, even when the individual deviances are large.
        const int N = 100_000_000;
        var poisson = family == Family.Poisson;
        var mean = poisson ? N / 2 : N / 4;
        int[] counts = [mean - transfer, mean + transfer, mean - transfer, mean + transfer];
        Response response = poisson ? Response.Poisson(counts) : Response.Binomial(counts, N / 2);
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var spec = new RegressionSpec(design, response, poisson ? Link.Log : Link.Logit).WithVarying(Groups([1, 1, 2, 2]), design);
        var mixed = new MixedDesign(spec);
        mixed.Update([1]);
        var quadrature = new GroupQuadrature(response, mixed, 2);
        var center = poisson ? Math.Log(mean) : 0;
        var weight = poisson ? mean : mean / 2;
        var correction = quadrature.Correct([center, center, center, center], [0, 0], [weight, weight, weight, weight]);
        var expected = (poisson ? 1.0 / 36 : -1.0 / 12) / N;
        Assert.Equal(expected, correction / 2, 5e-11);
    }

    [Fact]
    public void QuadratureKeepsTheSameLikelihoodDifferencesInTheTail()
    {
        // At -1000 the mean rounds to zero, but the log probability stays finite.
        // At zero the Poisson mean is one and the binomial probability is a half.
        const int Count = 2000;
        Check(Response.Poisson([Count]), 1 - 1000.0 * Count);
        Check(Response.Binomial([Count], Count), Count * (Math.Log(2) - 1000));

        void Check(Response response, double difference)
        {
            var center = new QuadratureRow(response, 0, 0);
            var tail = new QuadratureRow(response, 0, -1000);
            var (score, loss) = center.AtStep(-1000);
            Assert.Equal(Count, score);
            Assert.Equal(difference, -1000 * center.Score - loss, 5e-10);
            Assert.Equal(-difference, 1000 * tail.Score - tail.AtStep(1000).Loss, 5e-10);
        }
    }

    [Theory]
    [InlineData(-0.376)]
    [InlineData(-0.375)]
    [InlineData(0.375)]
    [InlineData(0.376)]
    public void NodeScoresAndLikelihoodChangesAgreeAcrossTheSeriesBoundary(double step)
    {
        // At moderate counts the log kernels give an independent check for both signs of the logit.
        Check(Response.Poisson([7]), 2);
        Check(Response.Binomial([7], 10), 2);
        Check(Response.Binomial([7], 10), -2);

        void Check(Response response, double center)
        {
            var row = new QuadratureRow(response, 0, center);
            var (score, loss) = row.AtStep(step);
            var start = CountRow.Evaluate(response, 0, center);
            var end = CountRow.Evaluate(response, 0, center + step);
            Assert.Equal(end.Score, score, 1e-13);
            Assert.Equal(end.LogKernel - start.LogKernel, step * row.Score - loss, 1e-13);
        }
    }

    [Theory]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void ManyNodesGiveTheMarginalLikelihood(Family family)
    {
        // Integrate the likelihood of each group at the estimates with another rule.
        var spec = Schools(family);
        var fit = Fit(spec, 60);
        var deviation = Math.Sqrt(fit.Varying[0].Covariance[0, 0]);
        var block = spec.Varying[0];
        var options = new IntegrationOptions { AbsoluteTolerance = 0, RelativeTolerance = 1e-12 };
        var total = 0.0;
        for (var g = 0; g < block.Groups.Count; g++)
        {
            var rows = Enumerable.Range(0, block.Groups.RowCount).Where(i => block.Groups.Codes[i] == g).ToArray();
            var result = Integrate.GaussKronrod(u => Math.Exp(rows.Sum(i => LogProbability(i, u)) - 0.5 * u * u), -12, 12, options);
            Assert.True(result.Converged);
            total += Math.Log(result.Value / Math.Sqrt(2 * Math.PI));
        }

        Assert.Equal(total, fit.LogLikelihood, 1e-10);
        Assert.NotEqual(total, Fit(spec, 1).LogLikelihood, 1e-2);

        double LogProbability(int i, double u)
        {
            var eta = Shift(i) + fit.Coefficients[0] + fit.Coefficients[1] * spec.Design[i, 1]
                + deviation * block.Design[i, 0] * u;
            return spec.Response switch
            {
                BinomialResponse b => -Math.Log(1 + Math.Exp(b.Successes[i] == 1 ? -eta : eta)),
                PoissonResponse p => p.Counts[i] * eta - Math.Exp(eta) - Enumerable.Range(1, p.Counts[i]).Sum(k => Math.Log(k)),
                _ => throw new InvalidOperationException(),
            };
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(25)]
    public void TheEstimatesMaximizeTheQuadratureCriterionOfEachOrder(int order)
    {
        // A small order has a maximum of its own, so a gradient that ignored how the nodes move would stop elsewhere. Hold one
        // coefficient away from its estimate with an offset, and check that the likelihood falls by the same amount on each side.
        foreach (var family in new[] { Family.Binomial, Family.Poisson })
        {
            const double Step = 0.02;
            var spec = Schools(family);
            var fit = Fit(spec, order);
            for (var column = 0; column < 2; column++)
            {
                var below = Fit(Held(column, fit.Coefficients[column] - Step), order).LogLikelihood;
                var above = Fit(Held(column, fit.Coefficients[column] + Step), order).LogLikelihood;
                Assert.True(below < fit.LogLikelihood && above < fit.LogLikelihood);
                var slope = (above - below) / (2 * Step);
                Assert.InRange(Math.Abs(slope), 0, 0.02);
            }

            RegressionSpec Held(int column, double value)
            {
                var n = spec.Design.RowCount;
                var offset = Enumerable.Range(0, n).Select(i => Shift(i) + value * spec.Design[i, column]).ToArray();
                var x = Enumerable.Range(0, n).Select(i => spec.Design[i, 1]).ToArray();
                var design = column == 1 ? new DesignMatrixBuilder(n).Intercept().Build()
                    : new DesignMatrixBuilder().Continuous<double>("x", x).Build();
                return new RegressionSpec(design, spec.Response, spec.Link, Offset.Fixed(offset))
                    .WithVarying(spec.Varying[0].Groups, spec.Varying[0].Design);
            }
        }
    }

    [Fact]
    public void EqualGroupsGiveNoVariance()
    {
        // Every group has the same counts, so the maximum is at zero variance, where every order gives the ordinary fit.
        var keys = Enumerable.Range(0, 24).Select(i => i / 4).ToArray();
        var design = new DesignMatrixBuilder(24).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial(keys.Select((_, i) => i % 4 == 0 ? 1 : 0).ToArray(), 1), Link.Logit)
            .WithVarying(Groups(keys), design);
        foreach (var order in new[] { 1, 2, 25 })
        {
            var fit = Fit(spec, order);
            Assert.True(fit.IsSingular);
            Assert.Equal(-Math.Log(3), fit.Coefficients[0], 1e-7);
            Assert.Equal(6 * Math.Log(0.25) + 18 * Math.Log(0.75), fit.LogLikelihood, 1e-10);
        }
    }

    [Fact]
    public void NodesWhereThePoissonMeanOverflowsAddNothing()
    {
        // A search can try a very large factor. The mean at the outer nodes is then above the largest double.
        const double Factor = 100;
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([0, 0, 0, 0]), Link.Log).WithVarying(Groups([1, 1, 2, 2]), design);
        var mixed = new MixedDesign(spec);
        mixed.Update([Factor]);
        // The mode solves u = -2 a exp(a u).
        var mode = 0.0;
        for (var i = 0; i < 200; i++)
        {
            var mean = Math.Exp(Factor * mode);
            mode -= (mode + 2 * Factor * mean) / (1 + 2 * Factor * Factor * mean);
        }

        var weight = Math.Exp(Factor * mode);
        var deviation = 1 / Math.Sqrt(1 + 2 * weight * Factor * Factor);
        Assert.Equal(double.PositiveInfinity, Math.Exp(Factor * (mode + deviation * GaussHermiteRule.Create(256).Nodes[^1])));
        var quadrature = new GroupQuadrature(spec.Response, mixed, 256);
        var correction = quadrature.Correct(new double[4], [mode, mode], [weight, weight, weight, weight]);
        // The likelihood of two zeros is about the probability that the effect is negative.
        var laplace = 0.5 * mode * mode + 2 * weight + Math.Log(1 / deviation);
        Assert.Equal(-Math.Log(0.5), laplace + correction / 2, 0.02);
        Assert.All(quadrature.Scores, item => Assert.True(double.IsFinite(item.Mean) && double.IsFinite(item.Shift)));
        double[] third = [1, 1, 1, 1];
        double[] solutions = [1, 1, 1, 1];
        double[] movement = [1, 1];
        quadrature.CorrectDerivatives(third, solutions, movement);
        Assert.All([.. third, .. solutions, .. movement], value => Assert.True(double.IsFinite(value)));
    }

    [Fact]
    public void TheMethodNeedsOneEffectPerGroupAndCounts()
    {
        var schools = Schools(Family.Binomial);
        var block = schools.Varying[0];
        var crossed = schools.WithVarying(GroupIndex.Create(Series.Create(Enumerable.Range(0, 96).Select(i => i % 5).ToArray(),
            name: "reader"), [0, 1, 2, 3, 4]), block.Design);
        Assert.Equal("method", Rejected(crossed).ParamName); // Two blocks.
        var slopes = new RegressionSpec(schools.Design, schools.Response, schools.Link).WithVarying(block.Groups, schools.Design);
        Assert.Equal("method", Rejected(slopes).ParamName); // Two columns.
        var gaussian = new RegressionSpec(schools.Design, Response.Gaussian(Enumerable.Range(0, 96).Select(i => Math.Sin(i)).ToArray()),
            Link.Identity).WithVarying(block.Groups, block.Design);
        Assert.Equal("method", Rejected(gaussian).ParamName);
        foreach (var order in new[] { -1, 0, 257 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("quadratureOrder", () => GeneralizedLinearMixedModel.Fit(schools,
                MixedModelMethod.AdaptiveQuadrature, quadratureOrder: order));
        }

        var defaults = GeneralizedLinearMixedModel.Fit(schools, MixedModelMethod.AdaptiveQuadrature).GetFitOrThrow();
        Assert.Equal(25, defaults.QuadratureOrder);
        Assert.Equal(0, GeneralizedLinearMixedModel.Fit(gaussian).GetFitOrThrow().QuadratureOrder);
        Assert.Equal(MixedModelMethod.Laplace, GeneralizedLinearMixedModel.Fit(schools).GetFitOrThrow().Method);

        static ArgumentException Rejected(RegressionSpec spec) => Assert.Throws<ArgumentException>(
            () => GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature));
    }

    [Fact]
    public void RecordedRefitsKeepTheObservedQuadratureOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = Schools(Family.Binomial);
        var smaller = spec.Without(spec.Design.Schema.Term("x"));
        var options = new MixedFitOptions { Method = MixedModelMethod.AdaptiveQuadrature, QuadratureOrder = 9 };
        var reduced = GeneralizedLinearMixedModel.Fit(smaller, options,
            TestContext.Current.CancellationToken).GetFitOrThrow();
        var full = GeneralizedLinearMixedModel.Fit(spec, options,
            TestContext.Current.CancellationToken).GetFitOrThrow();
        using var file = new MemoryStream();
        full.Record!.Save(file);
        file.Position = 0;
        var saved = FitRecord.Load(file);
        Assert.Equal(options, saved.Mixed);
        Assert.Equal(9, saved.EffectiveQuadratureOrder);
        Assert.Equal(full.QuadratureOrder, saved.EffectiveQuadratureOrder);

        var expected = ParametricBootstrapTest.Compare(reduced, full, 1, 5, cancellationToken: token);
        foreach (var policy in new[] { RefitPolicy.LibraryDefaults, RefitPolicy.InheritObserved })
        {
            var recorded = ParametricBootstrapTest.CompareMixedRecorded(reduced, full, 1, 5, policy, cancellationToken: token);
            Assert.Equal(expected.Replicates[0], recorded.Replicates[0]);
            Assert.Equal(9, recorded.ReducedRefits!.Replicates[0]!.EffectiveQuadratureOrder);
            Assert.Equal(9, recorded.FullRefits!.Replicates[0]!.EffectiveQuadratureOrder);
        }

        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.CompareMixedRecorded(reduced, full, 1, 5,
            RefitPolicy.Explicit, options, options with { QuadratureOrder = 8 }, cancellationToken: token));
    }

    [Fact]
    public void BootstrapRefitsUseTheSameMethodAndOrder()
    {
        var spec = Schools(Family.Binomial);
        var smaller = spec.Without(spec.Design.Schema.Term("x"));
        var (reduced, full) = (Fit(smaller, 9), Fit(spec, 9));
        var test = ParametricBootstrapTest.Compare(reduced, full, replicates: 20, seed: 5,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2 * (full.LogLikelihood - reduced.LogLikelihood), test.Statistic);
        Assert.Equal(0, test.Failed);

        // The refits of one node are those of Laplace, and those of nine nodes are not.
        var laplace = Statistics(GeneralizedLinearMixedModel.Fit(smaller).GetFitOrThrow(), GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow());
        var single = Statistics(Fit(smaller, 1), Fit(spec, 1));
        Assert.NotEqual(laplace[0], test.Replicates[0].Statistic, 1e-4);
        Assert.Equal(laplace[0], single[0], 1e-3);
        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(Fit(smaller, 8), full, 1, 5,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(
            GeneralizedLinearMixedModel.Fit(smaller).GetFitOrThrow(), full, 1, 5,
            cancellationToken: TestContext.Current.CancellationToken));

        static double[] Statistics(MixedModelFit reduced, MixedModelFit full) =>
            [.. ParametricBootstrapTest.Compare(reduced, full, 1, 5,
                cancellationToken: TestContext.Current.CancellationToken).Replicates.Select(r => r.Statistic)];
    }

    private static MixedModelFit Fit(RegressionSpec spec, int order,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic) =>
        GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, tolerance: 1e-9, factorization: factorization,
            quadratureOrder: order).GetFitOrThrow();

    private static double Shift(int row) => 0.15 * Math.Cos((row + 1) * 1.1);

    private static GroupIndex<int> Groups(int[] keys) =>
        GroupIndex.Create(Series.Create(keys, name: "school"), keys.Distinct().ToArray());

    // The data of mixed_models.R: one answer or count per row, six rows per school. Intercepts vary for the answers and slopes
    // for the counts.
    private static RegressionSpec Schools(Family family)
    {
        double[] pattern = [-2, -1, 0, 0, 1, 2];
        var n = 96;
        var (x, shift, keys, response) = (new double[n], new double[n], new int[n], new int[n]);
        for (var row = 0; row < n; row++)
        {
            var i = row + 1;
            var g = row / 6 + 1;
            keys[row] = g;
            x[row] = pattern[row % 6];
            shift[row] = Shift(row);
            var effect = 0.9 * Math.Sin(g * 1.7) + x[row] * (0.2 * Math.Sin(g * 1.7) + 0.35 * Math.Cos(g * 0.9));
            var eta = 0.4 * x[row] + effect + 0.4 * Math.Sin(i * 2.3) + 0.2 * Math.Cos(i * 0.7) + shift[row];
            var wave = Math.Sin(i * i);
            response[row] = family == Family.Binomial ? (1.5 * wave < eta ? 1 : 0) : (int)Math.Round(Math.Exp(0.8 * eta + 0.4 * wave));
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var offset = Offset.Fixed(shift);
        return family == Family.Binomial
            ? new RegressionSpec(design, Response.Binomial(response, 1), Link.Logit, offset)
                .WithVarying(Groups(keys), new DesignMatrixBuilder(n).Intercept().Build())
            : new RegressionSpec(design, Response.Poisson(response), Link.Log, offset)
                .WithVarying(Groups(keys), new DesignMatrixBuilder().Continuous<double>("x", x).Build());
    }
}
