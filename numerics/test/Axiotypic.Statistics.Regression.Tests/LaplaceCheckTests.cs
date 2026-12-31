// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The check that a Laplace fit did not make a standard deviation of the groups too large.</summary>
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

    // The expected answers come from a separate program. It adds the likelihood over a fine grid of both deviations. It holds one
    // standard deviation at the estimate and then at a value 1.25 times smaller, and searches for the best value of all else.
    [Theory]
    [InlineData(Covariance.Unstructured, 3, "110001010110100100", false, true)]
    [InlineData(Covariance.Unstructured, 4, "11111111101100000111", false, true)]
    [InlineData(Covariance.Diagonal, 5, "111111111111111111111000010110000001111100000", true, false)]
    [InlineData(Covariance.Unstructured, 5, "00100000130000000014011100001842000001100035<00000", false, false)]
    public void ItTestsAnInterceptAndASlope(Covariance structure, int size, string answers, bool isInterceptTooLarge, bool isSlopeTooLarge)
    {
        // The last case has Poisson counts, and "<" is a count of 12.
        ArgumentNullException.ThrowIfNull(answers);
        int[] counts = [.. answers.Select(answer => answer - '0')];
        foreach (var unit in new[] { 1, 1e-9, 1e9 })
        {
            var line = new DesignMatrixBuilder(counts.Length).Intercept()
                .Continuous("x", [.. Enumerable.Range(0, counts.Length).Select(i => unit * (i % size - (size - 1) / 2))]).Build();
            var spec = new RegressionSpec(line, counts.Max() == 1 ? Response.Binomial(counts, 1) : Response.Poisson(counts), counts.Max() == 1 ? Link.Logit : Link.Log)
                .WithVarying(Group([.. Enumerable.Range(0, counts.Length).Select(i => i / size)]), line, structure);
            var fit = Fit(spec);
            Assert.Equal([isInterceptTooLarge, isSlopeTooLarge], fit.OverestimatedDeviations!);
            Assert.Equal(isInterceptTooLarge || isSlopeTooLarge, fit.IsVariationOverestimated);
        }
    }

    // The inner groups have this number of rows. The outer groups cross them, or each has two of them. The expected answers come
    // from the same program as those for slopes.
    [Theory]
    [InlineData(true, 6, "000000111111101111101101111111111111000000", true, true)]
    [InlineData(true, 6, "010001111111101011011111111011110010111011111011011011", false, false)]
    [InlineData(true, 6, "111111100000000000100100100100100100100100000000000000000000111101100100", false, false)]
    [InlineData(false, 6, "111111111111000000101111111111111111", true, true)]
    [InlineData(false, 4, "111111111111111100110100", false, true)]
    [InlineData(false, 4, "00000000000000000000111101000000", true, false)]
    public void ItTestsTwoGroupings(bool isCrossed, int size, string answers, bool isInnerTooLarge, bool isOuterTooLarge)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var ones = new DesignMatrixBuilder(answers.Length).Intercept().Build();
        var spec = new RegressionSpec(ones, Response.Binomial([.. answers.Select(answer => answer - '0')], 1), Link.Logit);
        var inner = Group([.. Enumerable.Range(0, answers.Length).Select(i => i / size)]);
        var outer = Group([.. Enumerable.Range(0, answers.Length).Select(i => isCrossed ? i % 3 : i / size / 2)], "outer");
        Assert.Equal([isInnerTooLarge, isOuterTooLarge], Fit(spec.WithVarying(inner, ones).WithVarying(outer, ones)).OverestimatedDeviations!);

        // The answers follow the order of the blocks.
        Assert.Equal([isOuterTooLarge, isInnerTooLarge], Fit(spec.WithVarying(outer, ones).WithVarying(inner, ones)).OverestimatedDeviations!);
    }

    [Fact]
    public void CrossedGroupingsCanHaveAPredictor()
    {
        // The predictor differs between the three outer groups. By importance sampling over the outer deviations, the most likely
        // standard deviations are 16.2 and 0.12. The Laplace fit gives 26.5 and 0.86.
        const string Answers = "111111000000111111000000101111111111000000";
        var ones = new DesignMatrixBuilder(Answers.Length).Intercept().Build();
        var line = new DesignMatrixBuilder(Answers.Length).Intercept().Continuous("x", [.. Enumerable.Range(0, Answers.Length).Select(i => i % 3 - 1.0)]).Build();
        var fit = Fit(new RegressionSpec(line, Response.Binomial([.. Answers.Select(answer => answer - '0')], 1), Link.Logit)
            .WithVarying(Group([.. Enumerable.Range(0, Answers.Length).Select(i => i / 3)]), ones)
            .WithVarying(Group([.. Enumerable.Range(0, Answers.Length).Select(i => i % 3)], "outer"), ones));
        Assert.Equal([true, true], fit.OverestimatedDeviations!);
    }

    // By importance sampling over the deviations of the columns, only the second standard deviation of the first example is too
    // large, and none of the second. The two calculations of the check disagree, so it must not decide. The groupings of the second
    // have the same number of groups, so either can be the inner one.
    [Theory]
    [InlineData("111101111101110101110111110101111111110101")]
    [InlineData("000000100000111111000000111110000000")]
    public void CrossedGroupingsHaveNoAnswerIfTheCalculationsDisagree(string answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var ones = new DesignMatrixBuilder(answers.Length).Intercept().Build();
        var spec = new RegressionSpec(ones, Response.Binomial([.. answers.Select(answer => answer - '0')], 1), Link.Logit);
        var rows = Group([.. Enumerable.Range(0, answers.Length).Select(i => i / 6)]);
        var columns = Group([.. Enumerable.Range(0, answers.Length).Select(i => i % 6)], "columns");
        Assert.Equal([null, null], Fit(spec.WithVarying(rows, ones).WithVarying(columns, ones)).OverestimatedDeviations!);
        Assert.Equal([null, null], Fit(spec.WithVarying(columns, ones).WithVarying(rows, ones)).OverestimatedDeviations!);
    }

    [Fact]
    public void AVeryLargeEstimateIsTestedFromASmallerValue()
    {
        // The integral for the first group is too much work at the estimate, but not at a value that is still too large.
        const int Rows = 16_000;
        double[] column = [10, .. new double[Rows], .. Enumerable.Repeat(1.0, 12)];
        double[] others = [.. new double[Rows + 1], .. Enumerable.Repeat(1.0, 12)];
        int[] groups = [.. new int[Rows + 1], .. Enumerable.Range(1, 12)];
        var fit = Fit(new RegressionSpec(new DesignMatrixBuilder().Continuous("others", others).Build(),
            Response.Binomial([4, .. Enumerable.Repeat(2, Rows), .. s_scores], 4), Link.Logit)
            .WithVarying(Group(groups), new DesignMatrixBuilder().Continuous("column", column).Build()));
        Assert.True(fit.IsVariationOverestimated);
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
    public void ASteepRowMakesTheWholeOuterGroupNeedTooMuchWork()
    {
        // Each outer group has four inner groups of one row, whose answers follow two waves. The last outer group has one row that
        // changes 1,000 times as fast as the others with the outer deviation, and an inner group of many rows that do not change.
        const int Inner = 80;
        const int Rows = 2000;
        const int Trials = 10;
        int[] successes =
        [
            .. Enumerable.Range(0, Inner).Select(k => (int)Math.Round(Trials / (1 + Math.Exp(-2.5 * Math.Sin(k / 4 * 2.0) - 2 * Math.Sin(k * 1.7))))),
            Trials,
            .. Enumerable.Repeat(Trials / 2, Rows),
        ];
        int[] groups = [.. Enumerable.Range(0, Inner + 1), .. Enumerable.Repeat(Inner + 1, Rows)];
        double[] column = [.. Enumerable.Repeat(1.0, Inner), 1000, .. new double[Rows]];
        var ones = new DesignMatrixBuilder(groups.Length).Intercept().Build();
        var spec = new RegressionSpec(ones, Response.Binomial(successes, Trials), Link.Logit)
            .WithVarying(Group(groups), ones)
            .WithVarying(Group([.. groups.Select(group => group / 4)], "outer"), new DesignMatrixBuilder().Continuous("column", column).Build());
        var fit = GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions { UseSeveralStarts = true }, TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.DoesNotContain(0.0, fit.Factors.ToArray());
        Assert.Equal([null, null], fit.OverestimatedDeviations!);
    }

    [Fact]
    public void OnlyALaplaceFitWithOneOrTwoDeviationsHasTheCheck()
    {
        Assert.False(MixedFitExamples.All["reml"]().IsVariationOverestimated);
        Assert.False(MixedFitExamples.All["quadrature"]().IsVariationOverestimated);
        Assert.False(MixedFitExamples.All["poisson"]().IsVariationOverestimated);

        // This model has an intercept and a slope for one grouping, and an intercept for another.
        Assert.Null(MixedFitExamples.All["binomial"]().IsVariationOverestimated);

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
        const string Warning = "The Laplace approximation probably overestimated how much the groups vary.";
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

    [Theory]
    [InlineData(5, "111111111111111111111000010110000001111100000", "for 'Intercept' of 'group'. Do not")]
    [InlineData(3, "110001010110100100", "for 'x' of 'group'. Do not")]
    public void TheWarningNamesTheDeviations(int size, string answers, string names)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var line = new DesignMatrixBuilder(answers.Length).Intercept()
            .Continuous("x", [.. Enumerable.Range(0, answers.Length).Select(i => (double)(i % size - (size - 1) / 2))]).Build();
        var fit = Fit(new RegressionSpec(line, Response.Binomial([.. answers.Select(answer => answer - '0')], 1), Link.Logit)
            .WithVarying(Group([.. Enumerable.Range(0, answers.Length).Select(i => i / size)]), line, size == 5 ? Covariance.Diagonal : Covariance.Unstructured));
        var warning = Warnings(fit)[^1];
        Assert.Contains(names, warning, StringComparison.Ordinal);
        Assert.Contains("Adaptive quadrature cannot fit", warning, StringComparison.Ordinal);
    }

    private static string[] Warnings(MixedModelFit fit) => [.. fit.ToContent(ContentOptions.Default).Blocks.OfType<CalloutBlock>()
        .Select(callout => string.Concat(callout.Text.Runs.Select(run => run.Text)))];

    private static MixedModelFit Fit(RegressionSpec spec) => GeneralizedLinearMixedModel.Fit(spec).GetFitOrThrow();

    private static GroupIndex<int> Group(int[] codes, string name = "group") => GroupIndex.Create(Series.Create(codes, name: name), codes.Distinct().Order().ToArray());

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
