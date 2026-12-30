// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Mixed models of counts whose likelihood has more than one peak, and the setting that searches from several starts.</summary>
/// <remarks>
/// The expected values come from the covariance matrix of the rows, which the solver never forms. For quadrature, they come from a
/// sum over a fine grid.
/// </remarks>
public sealed class CountLikelihoodPeaksTests
{
    private static readonly int[] s_pairs = [0, 0, 1, 1, 2, 2];
    private static readonly int[] s_fourPairs = [0, 0, 1, 1, 2, 2, 3, 3];
    private static readonly int[] s_triples = [0, 0, 0, 1, 1, 1, 2, 2, 2];

    // Each set of coefficients and covariances is near the highest known peak. A binomial response has 20 trials in each row.
    private static readonly Dictionary<string, Example> s_examples = new()
    {
        ["line, Poisson"] = new(Family.Poisson, [45, 86, 1, 5, 0, 1], [0, 1, 7, 5, -1, -1], [3.59756, 0.893173],
            new Term(s_pairs, [1.3715, -1.6583, 2.0051])),
        ["line, binomial"] = new(Family.Binomial, [0, 8, 4, 16, 11, 4], [-9, -3, 3, 2, -1, -1], [2.73175, -0.156538],
            new Term(s_pairs, [5.3723, -3.7209, 2.5772])),
        ["independent line, Poisson"] = new(Family.Poisson, [0, 2, 29, 9, 1, 0], [6, 6, 0, -2, -3, -8], [3.33427, 0.370688],
            new Term(s_pairs, [0, 0, 0.51553])),
        ["independent line, binomial"] = new(Family.Binomial, [20, 18, 15, 18, 20, 17, 20, 20, 19],
            [3, 1, 0, -6, -6, -4, -5, -2, -2], [1.24162, -0.116588], new Term(s_triples, [0, 0, 0.93223])),
        ["crossed, Poisson"] = new(Family.Poisson, [1, 2, 166, 159, 2, 7], [2, 8, -5, -3, -3, 1], [2.3244, 0.00312412],
            new Term(s_pairs, [4.1658]), new Term([0, 1, 0, 1, 2, 0], [0])),
        ["nested, binomial"] = new(Family.Binomial, [19, 17, 11, 8, 18, 20], [-3, -6, 1, -3, -6, -4], [2.24479, 0.158081],
            new Term(s_pairs, [2.5201]), new Term([0, 1, 2, 3, 4, 5], [0])),
        ["intercept, Poisson"] = new(Family.Poisson, [0, 1, 5, 12, 3, 4, 2, 0], [8, 6, -2, 1, 1, 3, 9, 5], [0.308282, 0.104616],
            new Term(s_fourPairs, [1.8612])),
        ["intercept, binomial"] = new(Family.Binomial, [18, 19, 17, 17, 3, 2, 3, 10], [7, 3, 3, 5, -3, -7, -1, -4],
            [0.406694, -0.0373416], new Term(s_fourPairs, [3.8549])),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void SeveralStartsReachAHigherPeak(string name)
    {
        var example = s_examples[name];
        var expected = example.Approximate();
        var options = new MixedFitOptions { UseSeveralStarts = true };
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options, Token).GetFitOrThrow();
        Assert.InRange(fit.LogLikelihood, expected - 1e-6, expected + 0.01);
        Assert.Equal(example.Coefficients[1], fit.Coefficients[1], 0.01);
        Assert.True(fit.Record!.Mixed!.UseSeveralStarts);

        // One search stops at the lower peak.
        var usual = GeneralizedLinearMixedModel.Fit(example.Specify(), new MixedFitOptions(), Token).GetFitOrThrow();
        Assert.InRange(usual.LogLikelihood, expected - 4, expected - 0.3);
    }

    [Theory]
    [InlineData("intercept, Poisson")]
    [InlineData("intercept, binomial")]
    public void SeveralStartsReachAHigherPeakWithQuadrature(string name)
    {
        var example = s_examples[name];
        var options = new MixedFitOptions { Method = MixedModelMethod.AdaptiveQuadrature, UseSeveralStarts = true };
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options, Token).GetFitOrThrow();
        var usual = GeneralizedLinearMixedModel.Fit(example.Specify(), options with { UseSeveralStarts = false }, Token).GetFitOrThrow();
        Assert.InRange(fit.LogLikelihood, usual.LogLikelihood + 0.1, usual.LogLikelihood + 4);
        var estimates = example with
        {
            Coefficients = [fit.Coefficients[0], fit.Coefficients[1]],
            Terms = [new Term(s_fourPairs, [fit.Varying[0].Covariance[0, 0]])],
        };
        Assert.Equal(estimates.Integrate(), fit.LogLikelihood, 1e-4);
    }

    [Fact]
    public void AnotherStartCanGiveAFitWhenTheFirstSearchRunsOutOfSteps()
    {
        var example = s_examples["line, binomial"];
        var options = new MixedFitOptions { MaxIterations = 30 };
        Assert.IsType<NotConverged>(GeneralizedLinearMixedModel.Fit(example.Specify(), options, Token).Result.Value);
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options with { UseSeveralStarts = true }, Token).GetFitOrThrow();
        Assert.InRange(fit.LogLikelihood, example.Approximate() - 1e-6, example.Approximate() + 0.01);
        Assert.InRange(fit.Iterations, 1, 30);
    }

    [Fact]
    public void AnUnfinishedSearchHidesAFitOnlyIfItIsClearlyHigherThanEveryFit()
    {
        // The log likelihood of the usual fit is -20.2562 and that of a second fit is -20.2476, which is too close to replace it. An
        // unfinished search reaches -20.2427. That is more than 0.01 above the usual fit but not above the second one.
        var example = new Example(Family.Binomial, [2, 13, 14, 18, 7, 15, 15, 15], [7, -2, -4, 3, -4, -1, 3, -7], [0, 0],
            new Term(s_fourPairs, [1, 0.5, 1]));
        var options = new MixedFitOptions { MaxIterations = 16, Tolerance = 0.1 };
        var usual = GeneralizedLinearMixedModel.Fit(example.Specify(), options, Token).GetFitOrThrow();
        var fit = GeneralizedLinearMixedModel.Fit(example.Specify(), options with { UseSeveralStarts = true }, Token).GetFitOrThrow();
        Assert.Equal(usual.LogLikelihood, fit.LogLikelihood);
    }

    [Theory]
    [InlineData("reml")]
    [InlineData("ml")]
    [InlineData("binomial")]
    [InlineData("poisson")]
    [InlineData("quadrature")]
    public void SeveralStartsKeepAResultThatIsAlreadyTheHighest(string name)
    {
        var usual = MixedFitExamples.All[name]();
        var options = new MixedFitOptions
        {
            Method = usual.Method,
            QuadratureOrder = usual.Method == MixedModelMethod.AdaptiveQuadrature ? usual.QuadratureOrder : 25,
            UseSeveralStarts = true,
        };
        var fit = GeneralizedLinearMixedModel.Fit(usual.Specification, options, Token).GetFitOrThrow();
        Assert.Equal(usual.LogLikelihood, fit.LogLikelihood);
        Assert.Equal(usual.Iterations, fit.Iterations);
        Assert.Equal(usual.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
    }

    // The covariance of a term holds the variance of the intercept. For a line, the covariance and the variance of the slope follow.
    private sealed record Term(int[] Keys, double[] Covariance);

    private sealed record Example(Family Family, int[] Y, double[] X, double[] Coefficients, params Term[] Terms)
    {
        private const int Trials = 20;

        public RegressionSpec Specify()
        {
            var one = new DesignMatrixBuilder(Y.Length).Intercept().Build();
            var line = new DesignMatrixBuilder().Intercept().Continuous("x", X).Build();
            var spec = Family == Family.Poisson ? new RegressionSpec(line, Response.Poisson(Y), Link.Log)
                : new RegressionSpec(line, Response.Binomial(Y, Trials), Link.Logit);
            return Terms.Select((term, j) => (term, j)).Aggregate(spec, (previous, item) => previous.WithVarying(
                GroupIndex.Create(Series.Create(item.term.Keys, name: $"g{item.j}"), item.term.Keys.Distinct().Order().ToArray()),
                item.term.Covariance.Length == 1 ? one : line,
                item.term.Covariance is [_, 0, _] ? Covariance.Diagonal : Covariance.Unstructured));
        }

        // The Laplace approximation of the log likelihood. With V as the covariance of the rows, the mode of the group effects is
        // f = V a, and Newton's method finds a.
        public double Approximate()
        {
            var n = Y.Length;
            var covariance = Enumerable.Range(0, n).Select(i => Enumerable.Range(0, n).Select(j => Terms.Sum(term =>
                term.Keys[i] != term.Keys[j] ? 0 : term.Covariance.Length == 1 ? term.Covariance[0]
                    : term.Covariance[0] + term.Covariance[1] * (X[i] + X[j]) + term.Covariance[2] * X[i] * X[j])).ToArray()).ToArray();
            var a = new double[n];
            var (value, determinant, step) = Expand(a);
            for (var iteration = 0; iteration < 100; iteration++)
            {
                // A shorter step is needed only if a full one lowers the density.
                var size = 1.0;
                var next = Move(size);
                while (Expand(next).Value < value && size > 1e-10)
                {
                    next = Move(size /= 2);
                }

                a = next;
                (value, determinant, step) = Expand(a);
            }

            Assert.All(step, change => Assert.InRange(change, -1e-8, 1e-8));
            return value - determinant / 2;

            double[] Move(double size) => [.. a.Zip(step, (at, change) => at + size * change)];

            // The log density at the group effects V a, the log determinant of I + V W and the Newton step for a.
            (double Value, double LogDeterminant, double[] Step) Expand(double[] at)
            {
                double[] effects = [.. covariance.Select(row => row.Zip(at, (left, right) => left * right).Sum())];
                var rows = Enumerable.Range(0, n).Select(i => Evaluate(i, effects[i])).ToArray();

                // Solve (I + W V) step = y - mean - a.
                var matrix = Enumerable.Range(0, n).Select(i => Enumerable.Range(0, n + 1).Select(j => j == n
                    ? Y[i] - rows[i].Mean - at[i] : (i == j ? 1 : 0) + rows[i].Weight * covariance[i][j]).ToArray()).ToArray();
                var logDeterminant = 0.0;
                for (var k = 0; k < n; k++)
                {
                    logDeterminant += Math.Log(matrix[k][k]);
                    for (var i = 0; i < n; i++)
                    {
                        var factor = i == k ? 0 : matrix[i][k] / matrix[k][k];
                        for (var j = k; j <= n; j++)
                        {
                            matrix[i][j] -= factor * matrix[k][j];
                        }
                    }
                }

                return (rows.Sum(row => row.Log) - at.Zip(effects, (left, right) => left * right).Sum() / 2, logDeterminant,
                    [.. matrix.Select((row, k) => row[n] / row[k])]);
            }
        }

        // The log likelihood for a single variance, from a sum over a fine grid of standard normal deviations for each group.
        public double Integrate()
        {
            const double Width = 0.002;
            var deviation = Math.Sqrt(Terms.Single().Covariance.Single());
            var groups = Terms.Single().Keys.Select((key, i) => (key, i)).GroupBy(row => row.key, row => row.i);
            return groups.Sum(rows => Math.Log(Width / Math.Sqrt(2 * Math.PI) * Enumerable.Range(-6000, 12001).Sum(k =>
                Math.Exp(-k * Width * k * Width / 2 + rows.Sum(i => Evaluate(i, deviation * k * Width).Log)))));
        }

        // The log probability of a response, its mean and its variance, given the effect of its groups.
        private (double Log, double Mean, double Weight) Evaluate(int row, double effect)
        {
            var linear = Coefficients[0] + Coefficients[1] * X[row] + effect;
            if (Family == Family.Poisson)
            {
                var mean = Math.Exp(linear);
                return (Y[row] * linear - mean - LogFactorial(Y[row]), mean, mean);
            }

            var share = 1 / (1 + Math.Exp(-linear));
            return (Y[row] * linear - Trials * Math.Log(1 + Math.Exp(linear)) + LogFactorial(Trials) - LogFactorial(Y[row])
                - LogFactorial(Trials - Y[row]), Trials * share, Trials * share * (1 - share));

            static double LogFactorial(int count) => Enumerable.Range(1, count).Sum(k => Math.Log(k));
        }
    }
}
