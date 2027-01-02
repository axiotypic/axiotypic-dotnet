// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;

namespace Axiotypic.MachineLearning.Bayesian;

public sealed class PosteriorShapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Reference() =>
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
    ];

    private static ReadOnlyDataFrame Queries() =>
        [ReadOnlySeries.Create(["B", "C"], name: "group"), ReadOnlySeries.Create([12d, 8], name: "age")];

    private static RegressionSpec Spec()
    {
        var age = Formula.Continuous<double>("age", Center.Mean);
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        return Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(Reference());
    }

    // Each row is one joint draw in the order intercept, age, B, C, age by B, age by C.
    private static readonly double[][] s_beta =
    [
        [-1.0, 0.2, 1.0, 1.5, 0.2, 0.1],
        [-0.5, -0.3, 0.5, 1.0, 0.6, 0.2],
        [-2.0, 0.4, 2.5, 0.2, -0.5, -0.1],
        [0.3, 0.5, -1.0, 0.5, 0.1, 0.2],
        [-1.5, 0.3, 0.1, 0.9, 0.2, -0.5],
        [-0.8, 0.1, 0.9, 1.8, 0.4, 0.7],
    ];

    private static readonly int[] s_counts = [1, 3, 2, 6, 4, 4];

    // No schema or library prediction calls. Average the two possible orders directly.
    private static double[] Comparisons(double[] beta, int query)
    {
        double Probability(double age, int group)
        {
            var intercept = beta[0] + (group == 0 ? 0 : beta[group + 1]);
            var slope = beta[1] + (group == 0 ? 0 : beta[group + 3]);
            return 1 / (1 + Math.Exp(-(intercept + slope * (age - 10))));
        }

        var x = query == 0 ? 12 : 8;
        var g = query == 0 ? 1 : 2;
        var ages = new[] { 8, 10, 12 };
        var groups = new[] { 0, 1, 2 };
        return
        [
            groups.Average(j => ages.Average(a => Probability(a, j))),
            groups.Average(j => Probability(x, j)),
            ages.Average(a => Probability(a, g)),
            Probability(x, g),
        ];
    }

    private static double Contribution(double[] means, int input)
    {
        var first = means[input + 1] - means[0];
        var second = means[3] - means[2 - input];
        return (first + second) / 2;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(256)]
    public void UnequalWeightsKeepEveryJointDrawAndGiveTheExplanationOfTheMean(int batchSize)
    {
        var beta = Tensor.Create(s_beta.SelectMany(row => row).ToArray(), [2, 3, 6]);
        var weights = Tensor.Create(s_counts.Select(n => (double)n).ToArray(), [2, 3]);
        var result = PosteriorShap.ExactFromCoefficients(Spec(), beta, Reference(), Queries(),
            PredictionScale.Probability, weights, limits: new ShapLimits { MaxBatchRows = batchSize },
            cancellationToken: Token);
        Assert.Equal(2, result.Chains);
        Assert.Equal(3, result.Draws);
        Assert.Equal(2, result.QueryCount);
        Assert.Equal(9, result.ReferenceCount);
        Assert.Equal(282, result.EvaluationCount);
        Assert.Equal(["age", "group"], result.InputNames.ToArray());
        Assert.Equal(PredictionScale.Probability, result.Scale);
        Assert.Equal(ShapMethod.Exact, result.Method);

        for (var query = 0; query < 2; query++)
        {
            var means = s_beta.Select(b => Comparisons(b, query)).ToArray();
            var average = new double[4];
            for (var i = 0; i < means.Length; i++)
            {
                var chain = i / 3;
                var draw = i % 3;
                var weight = s_counts[i] / 20.0;
                Assert.Equal(weight, result.Weights[chain, draw], 1e-15);
                Assert.Equal(means[i][0], result.BaseValues[chain, draw, query], 1e-14);
                Assert.Equal(means[i][3], result.Predictions[chain, draw, query], 1e-14);
                var prediction = result.BaseValues[chain, draw, query];
                for (var input = 0; input < 2; input++)
                {
                    Assert.Equal(Contribution(means[i], input), result.Values[chain, draw, query, input], 1e-14);
                    prediction += result.Values[chain, draw, query, input];
                }

                Assert.Equal(result.Predictions[chain, draw, query], prediction, 1e-14);
                for (var mask = 0; mask < 4; mask++)
                {
                    average[mask] += weight * means[i][mask];
                }
            }

            Assert.Equal(average[0], result.SummarizeBaseValue(query).Mean, 1e-14);
            Assert.Equal(average[3], result.SummarizePrediction(query).Mean, 1e-14);
            for (var input = 0; input < 2; input++)
            {
                var summary = result.SummarizeContribution(query, input, 0.5);
                Assert.Equal(Contribution(average, input), summary.Mean, 1e-14);
                Assert.Equal(0.5, summary.Level);
                Assert.Equal(SummaryInterval.Central, summary.IntervalKind);
                Assert.Equal(QuantileMethod.InvertedCdf, summary.QuantileMethod);

                // Integer frequencies give an independent quantile check. Ranks 5 and 15 of 20 bound the middle half.
                var ordered = means.SelectMany((m, i) => Enumerable.Repeat(Contribution(m, input), s_counts[i])).Order().ToArray();
                Assert.Equal(ordered.Count(x => x > 0) / 20.0, summary.ProbabilityPositive, 1e-14);
                Assert.Equal(ordered[4], summary.Lower, 1e-14);
                Assert.Equal(ordered[14], summary.Upper, 1e-14);
            }

            var meanBeta = Enumerable.Range(0, 6).Select(j => s_beta.Select((b, i) => b[j] * s_counts[i] / 20).Sum()).ToArray();
            var atMean = Comparisons(meanBeta, query);
            Assert.True(Math.Abs(atMean[3] - average[3]) > 1e-4);
            Assert.True(Math.Abs(Contribution(atMean, 0) - result.SummarizeContribution(query, 0).Mean) > 1e-4);
        }
    }

    [Fact]
    public void PosteriorContributionsPrintWithTheirIntervals()
    {
        var beta = Tensor.Create(s_beta.SelectMany(row => row).ToArray(), [2, 3, 6]);
        int[] counts = [1, 20, 10, 39, 29, 1];
        var weights = Tensor.Create(counts.Select(n => (double)n).ToArray(), [2, 3]);
        var result = PosteriorShap.ExactFromCoefficients(Spec(), beta, Reference(), Queries(),
            PredictionScale.Probability, weights, cancellationToken: Token);
        Assert.Contains("95% credible interval", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(TextContentWriter.Render(result), result.ToString());
        Assert.Contains("Exact SHAP on the Probability scale for 2 query rows and 9 reference rows.", result.ToString(), StringComparison.Ordinal);
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxDigits = null }).Blocks));
        Assert.Equal(["Input", "Posterior mean", "Lower", "Upper"], table.Columns.Select(column => column.Text.ToString()));
        // Expand integer frequencies into 100 observations. The inverse CDF gives ranks 3 and 98.
        // All contributions are bounded by one. Allow for rounding in the ordinary reference sum.
        const double Tolerance = 1e-14;
        var previous = double.PositiveInfinity;
        Assert.Equal(2, table.Rows.Length);
        foreach (var row in table.Rows)
        {
            var input = result.InputNames.IndexOf(row[0].ToString());
            var values = new List<double>();
            for (var chain = 0; chain < 2; chain++)
            {
                for (var draw = 0; draw < 3; draw++)
                {
                    var first = result.Values[chain, draw, 0, input];
                    var second = result.Values[chain, draw, 1, input];
                    values.AddRange(Enumerable.Repeat((Math.Abs(first) + Math.Abs(second)) / 2, counts[3 * chain + draw]));
                }
            }

            values.Sort();
            Assert.InRange(values.Average(), 0, previous);
            previous = values.Average();
            Assert.Equal(previous, double.Parse(row[1].ToString(), CultureInfo.InvariantCulture), Tolerance);
            Assert.Equal(values[2], double.Parse(row[2].ToString(), CultureInfo.InvariantCulture), Tolerance);
            Assert.Equal(values[97], double.Parse(row[3].ToString(), CultureInfo.InvariantCulture), Tolerance);
            var summary = result.SummarizeMeanAbsoluteContribution(input);
            Assert.Equal([summary.Mean, summary.Lower, summary.Upper],
                row.Skip(1).Select(cell => double.Parse(cell.ToString(), CultureInfo.InvariantCulture)));
        }

        var limited = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxRows = 1 }).Blocks));
        Assert.Equal(new OmittedRows(1, 1), limited.OmittedRows);
        Assert.Equal(table.Rows[0][0].ToString(), Assert.Single(limited.Rows)[0].ToString());
    }

    [Fact]
    public void MagnitudesAreAveragedOverQueriesBeforeTheDrawsAreWeighted()
    {
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([1d, 1], name: "a"),
            ReadOnlySeries.Create([1d, 1], name: "b"),
            ReadOnlySeries.Create([0d, 4], name: "x"),
            ReadOnlySeries.Create([1d, 2], name: "y"),
        ];
        var terms = Formula.Continuous<double>("a") + Formula.Continuous<double>("b") + Formula.Continuous<double>("x");
        var spec = Formula.Gaussian("y").On(Formula.Intercept + terms).Bind(rows);

        // The mean of x is 2, so a slope of 1 gives -2 and +2, and a slope of -2 gives +4 and -4.
        // The middle draw is missing and has no weight.
        var beta = Tensor.Create<double>([1, 0, 0, 1, double.NaN, 0, 0, 0, 1, 0, 0, -2], [1, 3, 4]);
        var result = PosteriorShap.ExactFromCoefficients(spec, beta, rows, rows, PredictionScale.Mean,
            Tensor.Create<double>([1, 0, 3], [1, 3]), cancellationToken: Token);
        Assert.Equal(2.5, result.SummarizeContribution(0, 2).Mean);
        Assert.Equal(-2.5, result.SummarizeContribution(1, 2).Mean);

        // The magnitudes are 2 and 4 with weights 1/4 and 3/4. Averaging over draws first would give 2.5.
        var half = result.SummarizeMeanAbsoluteContribution(2, 0.5);
        Assert.Equal((3.5, 0.5, 2, 4), (half.Mean, half.Level, half.Lower, half.Upper));
        Assert.Equal(1, half.ProbabilityPositive);
        Assert.Equal(QuantileMethod.InvertedCdf, half.QuantileMethod);

        // At 40% the lower endpoint is the 30th percentile, which is past the first quarter of the weight.
        var narrower = result.SummarizeMeanAbsoluteContribution(2, 0.4);
        Assert.Equal((3.5, 0.4, 4, 4), (narrower.Mean, narrower.Level, narrower.Lower, narrower.Upper));
        Assert.Equal(0.95, result.SummarizeMeanAbsoluteContribution(2).Level);

        // The other two inputs tie at zero and keep their order.
        Assert.Equal(0, result.SummarizeMeanAbsoluteContribution(0).Mean);
        Assert.Equal(0, result.SummarizeMeanAbsoluteContribution(1).ProbabilityPositive);
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(["x", "a", "b"], table.Rows.Select(row => row[0].ToString()));

        // The base values of the two weighted draws are 1 + 2 = 3 and 1 - 4 = -3.
        Assert.Contains("The posterior mean of the base value is -1.5.", result.ToString(), StringComparison.Ordinal);

        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.SummarizeMeanAbsoluteContribution(-1));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.SummarizeMeanAbsoluteContribution(3));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => result.SummarizeMeanAbsoluteContribution(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => result.SummarizeMeanAbsoluteContribution(0, 1));
    }

    // The reference is at x = 0 and every line goes through zero there, so a contribution is the slope times the query.
    private static PosteriorShapResult Slopes(double[] slopes, double[] queries, ShapLimits? limits = null)
    {
        ReadOnlyDataFrame training = [ReadOnlySeries.Create([0d, 1], name: "x"), ReadOnlySeries.Create([1d, 2], name: "y")];
        var spec = Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<double>("x")).Bind(training);
        var beta = Tensor.Create(slopes.SelectMany(slope => new[] { 0, slope }).ToArray(), [1, slopes.Length, 2]);
        ReadOnlyDataFrame reference = [ReadOnlySeries.Create([0d], name: "x")];
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create(queries, name: "x")];
        return PosteriorShap.ExactFromCoefficients(spec, beta, reference, rows, PredictionScale.Mean, limits: limits,
            cancellationToken: Token);
    }

    [Fact]
    public void AFormatterForTheScaleNamesItInTheReport()
    {
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<PredictionScale>((_, _) => RichContent.Create(new ParagraphBlock("average"))),
        };
        Assert.Contains("Exact SHAP on the average scale for", TextContentWriter.Render(Slopes([1], [1]), options), StringComparison.Ordinal);
    }

    [Fact]
    public void AMagnitudeSummaryStaysWithinTheStorageLimitOfTheResult()
    {
        // The result holds four arrays of 10,000 doubles, which leaves 180,000 bytes of the limit for a summary.
        const int Draws = 10_000;
        const long Limit = 500_000;
        var slopes = Enumerable.Range(0, Draws).Select(draw => 1d + draw % 2).ToArray();
        var result = Slopes(slopes, [1], new ShapLimits { MaxBytes = Limit });
        var size = result.SummarizeMeanAbsoluteContribution(0);
        Assert.Equal(1.5, size.Mean, 1e-12);
        Assert.Equal((1, 2), (size.Lower, size.Upper));
        var bytes = AllocationCounter.Allocated(() => result.SummarizeMeanAbsoluteContribution(0));
        Assert.InRange(bytes, 1, Limit - 4 * sizeof(double) * Draws);
    }

    [Fact]
    public void APositiveMagnitudeDoesNotMeanAPositiveContribution()
    {
        // Both draws lower the prediction, so the magnitude is positive in each and the contribution in neither.
        var lower = Slopes([-1, -2], [1]);
        Assert.Equal(0, lower.SummarizeContribution(0, 0).ProbabilityPositive);
        Assert.Equal(1, lower.SummarizeMeanAbsoluteContribution(0).ProbabilityPositive);

        // Half of the smallest double rounds to zero, although one contribution is not zero.
        var smallest = Slopes([double.Epsilon], [0, 1]);
        Assert.Equal(1, smallest.SummarizeContribution(1, 0).ProbabilityPositive);
        Assert.Equal(0, smallest.SummarizeMeanAbsoluteContribution(0).ProbabilityPositive);
    }

    [Fact]
    public void EqualWeightsGiveOtherLimitsThanACoreSummaryOfTheSameValues()
    {
        // The reference inputs average 1 and the query is 3, so the contribution is twice the slope.
        ReadOnlyDataFrame reference = [ReadOnlySeries.Create([0d, 2], name: "x"), ReadOnlySeries.Create([1d, 5], name: "y")];
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], name: "x")];
        var spec = Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<double>("x")).Bind(reference);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        model.Deterministic("change", 2 * beta.Values[1]);
        var plain = model.SamplePrior(4, 8, Token);
        var changes = plain["change"].Draws().Order().ToArray();

        // Interpolation reads positions 1.75 and 3.25 of the four. The inverted CDF gives the first and the third.
        var (core, shap) = Summarize(plain);
        Assert.Equal(QuantileMethod.Linear, core.QuantileMethod);
        Assert.Equal(changes[0] + (0.75 * (changes[1] - changes[0])), core.Lower, 1e-12);
        Assert.Equal(changes[2] + (0.25 * (changes[3] - changes[2])), core.Upper, 1e-12);
        Assert.Equal(changes[0], shap.Lower, 1e-12);
        Assert.Equal(changes[2], shap.Upper, 1e-12);
        Assert.True(core.Lower - shap.Lower > 1e-3 && core.Upper - shap.Upper > 1e-3);

        // With weights, one of them zero, both packages use the same rule.
        (core, shap) = Summarize(plain.Reweight(draw => Math.Log(draw.Draw), smooth: false, cancellationToken: Token));
        Assert.Equal(shap.QuantileMethod, core.QuantileMethod);
        Assert.Equal(core.Lower, shap.Lower, 1e-12);
        Assert.Equal(core.Upper, shap.Upper, 1e-12);

        (ElementSummary, PosteriorShapSummary) Summarize(ParameterDraws source)
        {
            var result = PosteriorShap.Exact(spec, source, "beta", reference, query, PredictionScale.Mean, cancellationToken: Token);
            var (core, shap) = (source["change"].Summary(0, 0.5, Token), result.SummarizeContribution(0, 0, 0.5));
            Assert.Equal(core.IntervalLevel, shap.Level);
            Assert.Equal(core.IntervalKind, shap.IntervalKind);
            Assert.Contains("(InvertedCdf)", result.ToString(), StringComparison.Ordinal);
            return (core, shap);
        }
    }

    [Fact]
    public void RepeatedDrawHasZeroSpreadAndAnExcludedDrawKeepsItsPlace()
    {
        var beta = Tensor.Create<double>([.. s_beta[0], .. s_beta[0], .. s_beta[0], .. s_beta[0]], [2, 2, 6]);
        beta[1, 0, 0] = double.NaN;
        var weights = Tensor.Create<double>([1, 2, 0, 1], [2, 2]);
        var result = PosteriorShap.ExactFromCoefficients(Spec(), beta, Reference(), Queries(),
            PredictionScale.Probability, weights, cancellationToken: Token);
        Assert.Equal(0, result.Weights[1, 0]);
        Assert.True(double.IsNaN(result.Values[1, 0, 0, 0]));
        Assert.DoesNotContain("NaN", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(result.Predictions[0, 0, 1], result.Predictions[1, 1, 1]);
        var summary = result.SummarizeContribution(0, 0);
        Assert.Equal(0.95, summary.Level);
        Assert.Equal(summary.Mean, summary.Lower);
        Assert.Equal(summary.Mean, summary.Upper);
        Assert.Equal(result.Values[0, 0, 0, 0], summary.Mean);
        Assert.Throws<ArgumentOutOfRangeException>(() => result.SummarizePrediction(0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.SummarizeBaseValue(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.SummarizeContribution(0, 2));
    }

    [Theory]
    [InlineData(ParameterCoordinates.Values)]
    [InlineData(ParameterCoordinates.Standardized)]
    public void NamedCoefficientsUseTheSourceWeightsAndTheSameChainAndDraw(ParameterCoordinates coordinates)
    {
        var spec = Spec();
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 2), coordinates);
        model.Observe("hits", spec, beta);
        var options = new NutsOptions(42) { Chains = 2, Warmup = 40, Draws = 7 };
        var posterior = model.Sample(options, cancellationToken: Token);
        var source = posterior.Reweight(draw => Math.Log(1 + draw.Chain + draw.Draw), smooth: false, cancellationToken: Token);
        var result = PosteriorShap.Exact(spec, source, "beta", Reference(), Queries(), PredictionScale.Probability,
            limits: new ShapLimits { MaxBatchRows = 3 }, cancellationToken: Token);
        var weights = source.Weights();
        for (var c = 0; c < source.Chains; c++)
        {
            for (var d = 0; d < source.Draws; d++)
            {
                var joint = source.GetDraw(c, d);
                var parameters = Enumerable.Range(0, 6).Select(j => joint["beta", j]).ToArray();
                var means = Comparisons(parameters, 0);
                Assert.Equal(weights[c * source.Draws + d], result.Weights[c, d]);
                Assert.Equal(means[3], result.Predictions[c, d, 0], 1e-13);
                Assert.Equal(Contribution(means, 0), result.Values[c, d, 0, 0], 1e-13);
                Assert.Equal(Contribution(means, 1), result.Values[c, d, 0, 1], 1e-13);
            }
        }

        Assert.Throws<ArgumentException>(() => PosteriorShap.Exact(Spec(), source, "beta", Reference(),
            Queries(), PredictionScale.Probability, cancellationToken: Token));
    }
}
