// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The check that a Laplace fit did not make the standard deviation of the groups too large.</summary>
public sealed class LaplaceCheckTests
{
    // Twelve people answer four questions each.
    private static readonly int[] s_scores = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0, 2, 1];

    [Theory]
    [InlineData(new[] { 4, 4, 4, 4, 0, 0, 0, 0, 0, 0, 2, 1 }, 4, true)]
    [InlineData(new[] { 9, 9, 9, 9, 9, 0, 0, 0, 0, 5, 9, 0 }, 9, true)]
    [InlineData(new[] { 3, 2, 1, 4, 0, 2, 3, 1, 4, 2 }, 4, false)]
    [InlineData(new[] { 0, 2, 0, 2, 1, 0, 2, 2, 0, 1 }, 2, false)]
    [InlineData(new[] { 0, 0, 0, 0, 0, 0, 0, 40, 300, 2 }, 0, true)]
    [InlineData(new[] { 0, 1, 3, 2, 5, 0, 1, 8, 2, 4 }, 0, false)]
    public void ItAgreesWithASumOverAFineGrid(int[] counts, int trials, bool isTooLarge)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var fit = Fit(Specify(counts, trials));
        Assert.Equal(isTooLarge, fit.IsVariationOverestimated);

        // Compare the best likelihood for the estimate with that for a value 1.25 times smaller.
        var deviation = Math.Sqrt(fit.Varying[0].Covariance[0, 0]);
        Assert.Equal(isTooLarge, Best(deviation / 1.25) > Best(deviation));

        double Best(double scale)
        {
            // The log likelihood has one peak in the intercept, so a search by thirds finds it.
            var (low, high) = (-10 - 3 * scale, 10 + 3 * scale);
            while (high - low > 1e-4)
            {
                var (left, right) = (low + (high - low) / 3, high - (high - low) / 3);
                (low, high) = LogLikelihood(counts, trials, left, scale) < LogLikelihood(counts, trials, right, scale) ? (left, high) : (low, right);
            }

            return LogLikelihood(counts, trials, low, scale);
        }
    }

    [Theory]
    [InlineData("111010000011111111111101011111111111111110000110001111110000", true)]
    [InlineData("011111000001111100000111100000111110000011111000001111100000", false)]
    public void ItAllowsForPredictorsOffsetsAndLoadings(string answers, bool isTooLarge)
    {
        // Each group gives five answers, and the groups differ in the slope of the dose.
        ArgumentNullException.ThrowIfNull(answers);
        double[] doses = [.. Enumerable.Range(0, 60).Select(i => 0.5 * (1 + i % 5))];
        double[] ages = [.. Enumerable.Range(0, 60).Select(i => Math.Sin(i))];
        double[] known = [.. Enumerable.Range(0, 60).Select(i => 0.3 * Math.Cos(3 * i))];
        var population = new DesignMatrixBuilder().Intercept().Continuous("age", ages).Build();
        var spec = new RegressionSpec(population, Response.Binomial([.. answers.Select(answer => answer - '0')], 1), Link.Logit, Offset.Fixed(known))
            .WithVarying(Group([.. Enumerable.Range(0, 60).Select(i => i / 5)]), new DesignMatrixBuilder().Continuous("dose", doses).Build());
        var fit = Fit(spec);
        Assert.Equal(isTooLarge, fit.IsVariationOverestimated);

        var better = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 200).GetFitOrThrow();
        var ratio = Math.Sqrt(fit.Varying[0].Covariance[0, 0] / better.Varying[0].Covariance[0, 0]);
        Assert.InRange(ratio, isTooLarge ? 1.25 : 0.9, isTooLarge ? 1.4 : 1);
        Assert.False(better.IsVariationOverestimated);
    }

    [Fact]
    public void LargeCountsDoNotStopTheCheck()
    {
        Assert.False(Fit(Specify([900_000, 1_100_000, 800_000, 1_300_000, 1_000_000], 0)).IsVariationOverestimated);
        Assert.NotNull(Fit(Specify([0, 1, 0, 2, 1, 1_000_000], 0)).IsVariationOverestimated);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, 1e7)]
    [InlineData(1e170, 0)]
    [InlineData(1e-100, 0)]
    public void TheUnitsOfAPredictorDoNotMatter(double scale, double shift)
    {
        var ones = new DesignMatrixBuilder(12).Intercept().Build();
        double[] x = [.. Enumerable.Range(0, 12).Select(i => i % 2 * scale + shift)];
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(), Response.Binomial(s_scores, 4), Link.Logit)
            .WithVarying(Group([.. Enumerable.Range(0, 12)]), ones));
        Assert.True(fit.IsVariationOverestimated);
    }

    [Theory]
    [InlineData(1e164)]
    [InlineData(1e-100)]
    public void TheUnitsOfTheVaryingColumnDoNotMatter(double scale)
    {
        // The square of the standard deviation is outside the range of a double.
        var ones = new DesignMatrixBuilder(12).Intercept().Build();
        var column = new DesignMatrixBuilder().Continuous("scale", Enumerable.Repeat(scale, 12).ToArray()).Build();
        var fit = Fit(new RegressionSpec(ones, Response.Binomial(s_scores, 4), Link.Logit).WithVarying(Group([.. Enumerable.Range(0, 12)]), column));
        Assert.True(fit.IsVariationOverestimated);
    }

    [Fact]
    public void RowsThatDoNotDependOnTheParametersDoNotMatter()
    {
        // The log likelihood of the last 4,000 rows is so large that a double could not hold the difference that the check needs.
        int[] counts = [0, 0, 0, 0, 0, 0, 5, 10, 2];
        Assert.True(Fit(Specify(counts, 0)).IsVariationOverestimated);
        double[] column = [.. Enumerable.Repeat(1.0, 9), .. new double[4000]];
        double[] known = [.. new double[9], .. Enumerable.Repeat(Math.Log(2e9), 4000)];
        var design = new DesignMatrixBuilder().Continuous("one", column).Build();
        var fit = Fit(new RegressionSpec(design, Response.Poisson([.. counts, .. Enumerable.Repeat(2_000_000_000, 4000)]), Link.Log, Offset.Fixed(known))
            .WithVarying(Group([.. Enumerable.Range(0, 9), .. Enumerable.Repeat(9, 4000)]), design));
        Assert.True(fit.IsVariationOverestimated);
    }

    [Fact]
    public void AnIntegralThatNeedsTooMuchWorkGivesNoAnswer()
    {
        // The first row changes 1,000 times as fast with the deviation of its group as the others.
        const int Rows = 16_000;
        double[] column = [1000, .. new double[Rows], .. Enumerable.Repeat(1.0, 12)];
        int[] successes = [4, .. Enumerable.Repeat(2, Rows), .. s_scores];
        int[] groups = [.. new int[Rows + 1], .. Enumerable.Range(0, 12)];
        var ones = new DesignMatrixBuilder(groups.Length).Intercept().Build();
        var fit = Fit(new RegressionSpec(ones, Response.Binomial(successes, 4), Link.Logit)
            .WithVarying(Group(groups), new DesignMatrixBuilder().Continuous("column", column).Build()));
        Assert.Null(fit.IsVariationOverestimated);
        Assert.False(fit.IsSeparated);
        Assert.Empty(Warnings(fit));
        Assert.Contains("fitted by the Laplace approximation", fit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyALaplaceFitWithOneDeviationHasTheCheck()
    {
        Assert.False(MixedFitExamples.All["reml"]().IsVariationOverestimated);
        Assert.False(MixedFitExamples.All["quadrature"]().IsVariationOverestimated);
        Assert.Null(MixedFitExamples.All["binomial"]().IsVariationOverestimated);
        Assert.Null(MixedFitExamples.All["poisson"]().IsVariationOverestimated);

        // One node is the Laplace approximation.
        var one = GeneralizedLinearMixedModel.Fit(Specify(s_scores, 4), MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 1).GetFitOrThrow();
        Assert.True(one.IsVariationOverestimated);

        // The groups do not differ.
        var same = Fit(Specify([2, 2, 2, 2], 4));
        Assert.Equal(0, same.Varying[0].Covariance[0, 0]);
        Assert.False(same.IsVariationOverestimated);
    }

    [Fact]
    public void ThePrintedFitHasAWarning()
    {
        const string Warning = "The Laplace approximation overestimated how much the groups vary.";
        const string Note = "This fit is from a file, so it cannot show whether the Laplace approximation overestimated how much the groups vary.";
        var fit = Fit(Specify(s_scores, 4));
        Assert.StartsWith(Warning, Assert.Single(Warnings(fit)), StringComparison.Ordinal);
        Assert.Empty(Warnings(Fit(Specify([3, 2, 1, 4, 0, 2, 3, 1, 4, 2], 4))));

        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        var loaded = GeneralizedLinearMixedModel.Load(file);
        Assert.Null(loaded.IsVariationOverestimated);
        Assert.Empty(Warnings(loaded));
        Assert.Contains(Note, loaded.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Note, fit.ToString(), StringComparison.Ordinal);
    }

    private static string[] Warnings(MixedModelFit fit) => [.. fit.ToContent(ContentOptions.Default).Blocks.OfType<CalloutBlock>()
        .Select(callout => string.Concat(callout.Text.Runs.Select(run => run.Text)))];

    private static MixedModelFit Fit(RegressionSpec spec) => GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();

    private static GroupIndex<int> Group(int[] codes) => GroupIndex.Create(Series.Create(codes, name: "group"), codes.Distinct().Order().ToArray());

    /// <summary>One row for each group. Without trials, the response is Poisson.</summary>
    private static RegressionSpec Specify(int[] counts, int trials)
    {
        var ones = new DesignMatrixBuilder(counts.Length).Intercept().Build();
        var spec = trials > 0 ? new RegressionSpec(ones, Response.Binomial(counts, trials), Link.Logit)
            : new RegressionSpec(ones, Response.Poisson(counts), Link.Log);
        return spec.WithVarying(Group([.. Enumerable.Range(0, counts.Length)]), ones);
    }

    /// <summary>Gets the log likelihood, less a constant, from a sum over a fine grid of the deviations.</summary>
    private static double LogLikelihood(int[] counts, int trials, double intercept, double deviation)
    {
        const double Step = 2e-3;
        var total = 0.0;
        foreach (var group in counts.GroupBy(count => count))
        {
            double[] logs = [.. Enumerable.Range(-4000, 8001).Select(i =>
            {
                var u = i * Step;
                var eta = intercept + deviation * u;
                return -u * u / 2 + (trials == 0 ? group.Key * eta - Math.Exp(eta)
                    : -group.Key * Math.Log(1 + Math.Exp(-eta)) - (trials - group.Key) * Math.Log(1 + Math.Exp(eta)));
            })];
            var top = logs.Max();
            total += group.Count() * (top + Math.Log(logs.Sum(value => Math.Exp(value - top)) * Step));
        }

        return total;
    }
}
