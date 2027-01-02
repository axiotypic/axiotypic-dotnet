// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ResponseFitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static void AllNear(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < actual.Length; i++)
            Near(expected[i], actual[i]);
    }

    internal static void CheckOpinion(CountTable table, string model, int df, double deviance, ReadOnlySpan<double> expected)
    {
        var spec = OpinionSpec(table, model);
        var fit = MultinomialLogit.Fit(spec, 2, cancellationToken: Token).GetFitOrThrow();
        var other = MultinomialLogit.Fit(spec, 0, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(df, fit.DegreesOfFreedom);
        Assert.Equal(48 - df, fit.Rank);
        Near(deviance, fit.Deviance);
        Near(deviance, other.Deviance);
        var p = fit.Predict(spec.Design);
        AllNear(p, other.Predict(spec.Design));
        for (var i = 0; i < 24; i++)
        {
            var total = 0L;
            for (var c = 0; c < 3; c++)
            {
                var cell = i / 6 * 18 + c * 6 + i % 6;
                total += table.Counts[cell];
                Near(expected[cell], spec.Response.Trials[i] * p[i * 3 + c]);
            }
            Assert.Equal(total, spec.Response.Trials[i]);
        }
        var odds = AdjacentLogit.Contrast(fit, spec.Design, 0);
        var rebased = other.LogOdds(spec.Design, 0, 1);
        for (var i = 0; i < 24; i++)
        {
            Near(Math.Log(p[3 * i] / p[3 * i + 1]), odds.Values[i]);
            Near(odds.Values[i], rebased.Values[i]);
            for (var j = 0; j < 24; j++)
                Near(odds.Covariance[i, j], rebased.Covariance[i, j]);
        }
    }

    private static CategoricalResponseSpec OpinionSpec(CountTable table, string model, bool trend = false, bool tied = false)
    {
        var rows = Enumerable.Range(0, 24).ToArray();
        var design = new DesignMatrixBuilder(24).Intercept();
        var r = rows.Select(i => i / 12).ToArray();
        var s = rows.Select(i => i / 6 % 2).ToArray();
        var a = rows.Select(i => i % 6).ToArray();
        if (model.Contains('R', StringComparison.Ordinal))
            design.Continuous<int>("region", tied ? [.. rows.Select(i => r[i] * (1 - s[i]))] : r);
        if (model.Contains('S', StringComparison.Ordinal))
            design.Continuous<int>("sex", s);
        if (model.Contains('A', StringComparison.Ordinal))
        {
            if (trend)
                design.Continuous<int>("age", a);
            else
                design.Categorical<int>("age", a, [0, 1, 2, 3, 4, 5]);
        }
        if (!tied && model.Contains("RS", StringComparison.Ordinal))
            design.Interaction("region", "sex");
        if (model.Contains("ROA", StringComparison.Ordinal))
            design.Interaction("region", "age");
        if (model.Contains("SOA", StringComparison.Ordinal))
            design.Interaction("sex", "age");
        return CategoricalResponseSpec.FromTable(table, table.Axes[2], design.Build());
    }

    [Theory]
    [InlineData(false, false, false, false, 15, 199.90928947726252)]
    [InlineData(true, false, false, false, 15, 106.95182096953457)]
    [InlineData(true, false, false, true, 16, 112.35704794189250)]
    [InlineData(false, true, false, false, 19, 219.29849460909819)]
    [InlineData(false, false, true, false, 16, 207.99616216506556)]
    [InlineData(false, true, true, false, 20, 227.68565840872020)]
    public void C16PoolingAndDiscardingGiveDifferentExperiments(bool decided, bool trend, bool tied,
        bool additive, int df, double deviance)
    {
        var spec = OpinionSpec(IpfTests.Opinion(), additive ? "RO SO OA" : "RSO OA", trend, tied);
        var binary = decided ? BinaryComparison.Pool(spec, [0, 1], [2], Token) : BinaryComparison.Pool(spec, [0], [1], Token);
        var fit = binary.GetFitOrThrow();
        Assert.Equal(df, fit.DegreesOfFreedom);
        Near(deviance, fit.Deviance);
    }

    [Fact]
    public void C16StageConstantsAndDeviancesGiveOneJointLikelihood()
    {
        var spec = OpinionSpec(IpfTests.Opinion(), "RSO OA");
        int[] order = [2, 0, 1];
        var fit = ContinuationRatio.Fit(spec, order, Token).GetFitOrThrow();
        order[0] = 1;
        Assert.Equal([2, 0, 1], fit.Order.ToArray());
        var p = fit.Predict(spec.Design);
        var logMass = 0.0;
        var deviance = 0.0;
        for (var i = 0; i < 24; i++)
        {
            var n = spec.Response.Trials[i];
            var undecided = spec.Response.Counts[3 * i + 2];
            Assert.Equal(n, ((BinomialResponse)fit.Stages[0].Specification.Response).Trials[i]);
            Assert.Equal(n - undecided, ((BinomialResponse)fit.Stages[1].Specification.Response).Trials[i]);
            Near(1, p[3 * i] + p[3 * i + 1] + p[3 * i + 2]);
            logMass += LogFactorial(n);
            for (var c = 0; c < 3; c++)
            {
                var y = spec.Response.Counts[3 * i + c];
                logMass += y * Math.Log(p[3 * i + c]) - LogFactorial(y);
                deviance += 2 * y * Math.Log(y / (n * p[3 * i + c]));
            }
        }
        Near(logMass, fit.LogLikelihood);
        Near(deviance, fit.Deviance);
        Near(199.90928947726252 + 106.95182096953457, fit.Deviance);
        var separate = OneVsRest.Fit(spec, Token);
        var sum = separate.Sum(result => result.GetFitOrThrow().FittedValues[0]);
        Assert.True(Math.Abs(sum - 1) > 1e-5);
    }

    internal static double LogFactorial(int n) => Enumerable.Range(1, n).Sum(i => Math.Log(i));

    [Fact]
    public void EachPartitionKeepsItsOwnCountsAndDropsOnlyEmptyRiskSets()
    {
        var spec = Example([[1, 2, 3, 4], [0, 0, 0, 0], [0, 0, 5, 0], [4, 3, 2, 1], [7, 0, 0, 0]]);
        var singles = OneVsRest.Fit(spec, Token);
        var cumulative = CumulativeLogit.Separate(spec, Token);
        var stages = ContinuationRatio.Fit(spec, [2, 0, 3, 1], Token).GetFitOrThrow().Stages;

        int[] totals = [10, 5, 10, 7];
        Check(singles[0].GetFitOrThrow(), [1, 0, 4, 7], totals);
        Check(singles[1].GetFitOrThrow(), [2, 0, 3, 0], totals);
        Check(singles[2].GetFitOrThrow(), [3, 5, 2, 0], totals);
        Check(singles[3].GetFitOrThrow(), [4, 0, 1, 0], totals);
        Check(cumulative[0].GetFitOrThrow(), [1, 0, 4, 7], totals);
        Check(cumulative[1].GetFitOrThrow(), [3, 0, 7, 7], totals);
        Check(cumulative[2].GetFitOrThrow(), [6, 5, 9, 7], totals);
        Check(stages[0], [3, 5, 2, 0], totals);
        Check(stages[1], [1, 4, 7], [7, 8, 7]);
        Check(stages[2], [4, 1], [6, 4]);

        static void Check(BinomialFit fit, int[] events, int[] trials)
        {
            var response = (BinomialResponse)fit.Specification.Response;
            Assert.Equal(events, response.Successes.ToArray());
            Assert.Equal(trials, response.Trials.ToArray());
        }
    }

    internal static CategoricalResponseSpec Example(int[][] counts, double[]? x = null)
    {
        var axis = IpfTests.Axis("choice", counts[0].Length);
        var design = new DesignMatrixBuilder(counts.Length).Intercept();
        if (x != null)
            design.Continuous<double>("x", x);
        return CategoricalResponseSpec.Create(axis, Response.Multinomial(counts), design.Build());
    }

    internal static DesignMatrix At(CategoricalResponseSpec spec, params double[] x) =>
        spec.Design.Schema.Transform(DataFrame.Create(Series.Create(x, name: "x")));

    [Fact]
    public void C15InformationIncludesTheOffDiagonalBlocksAndTheReferenceUncertainty()
    {
        var spec = Example([[2, 3, 5], [4, 6, 10]]);
        var fit = MultinomialLogit.Fit(spec, 2, cancellationToken: Token).GetFitOrThrow();
        AllNear([0, 0], fit.Score);
        Near(30 * 0.2 * 0.8, fit.Information[0, 0]);
        Near(-30 * 0.2 * 0.3, fit.Information[0, 1]);
        Near(fit.Information[0, 1], fit.Information[1, 0]);
        Near(1.0 / 6 + 1.0 / 15, fit.Covariance[0, 0]);
        Near(1.0 / 15, fit.Covariance[1, 0]);
        Near(1.0 / 6 + 1.0 / 9, fit.LogOdds(spec.Design, 0, 1).Covariance[0, 1]);
    }

    [Fact]
    public void AClassTotalCanExceedInt32WhileAnObservedClassHasJustOneTrial()
    {
        var spec = Example([[1, 1_500_000_000], [0, 1_500_000_000]]);
        var fit = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal([1L, 3_000_000_000L], fit.ClassTotals.ToArray());
        Near(Math.Log(3e9), fit.Partial.Coefficients[0]);
        Near(-Math.Log(2), fit.ExtendedLogLikelihood - 0.5 * Math.Log(2 / (Math.PI * 3e9)));
        AllNear([0.5, 0.5, 0.5, 0.5], fit.Allocate(spec.Design, [1, 1]));
    }

    [Fact]
    public void C31LargeCountsConvergeAlthoughRoundingHidesTheLastGains()
    {
        // Near the maximum a step changes the loss by less than its rounding error, which grows with the counts.
        // The reference maximizes each likelihood separately with 60 digits.
        var spec = Example([[5920, 604, 3525], [4899, 588, 4469], [3892, 583, 5484], [2983, 551, 6458]], [0, 1, 2, 3]);
        var nominal = MultinomialLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        Check(nominal, [-2.2973888664276937, 0.1998150098886855, -0.51954783032910257, 0.43050444390586994],
            [0.0013085489650684644, 0.00039781493288703703, 0.00031359649392854297, 9.315097259529667e-5]);
        var cumulative = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        Check(cumulative, [0.36576038373770059, 0.61156475827742894, 0.40541230954151068],
            [0.00027988112829149938, 0.00028606730366232501, 8.2048121710635742e-5]);
        var adjacent = AdjacentLogit.Fit(spec, Token).GetFitOrThrow();
        Check(adjacent, [2.3199748655169699, -1.8007416669109149, -0.21531110510799812],
            [0.00052201077974517098, 0.00055085223204699232, 2.3283778087531668e-5]);
        var retrospective = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        AllNear(nominal.Coefficients, retrospective.Partial.Coefficients);

        static void Check(CategoryFit fit, double[] coefficients, double[] variances)
        {
            AllNear(coefficients, fit.Coefficients);
            for (var j = 0; j < variances.Length; j++)
                Assert.Equal(1, fit.Covariance[j, j] / variances[j], 1e-8);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void C31UnevenCountsDoNotHideTheLastGainsInRounding(int reference)
    {
        // The large class needs the loss to keep small relative changes of large means.
        // The reference maximizes the likelihood separately with 60 digits.
        var spec = Example([[1000, 5, 200000], [50, 1, 200000], [10, 5, 20000]], [0, 1, 2]);
        var fit = MultinomialLogit.Fit(spec, reference, cancellationToken: Token).GetFitOrThrow();
        // The intercepts and slopes against the first class.
        double[] expected = [-6.1413894742037319, 3.8143807482019717, 5.3079432540813579, 2.6633668124405923];
        for (var c = 1; c < 3; c++)
        {
            var intercept = expected[2 * c - 2];
            var slope = expected[2 * c - 1];
            AllNear([intercept, intercept + slope, intercept + 2 * slope], fit.LogOdds(spec.Design, c, 0).Values);
        }
        Assert.IsType<ProfileLikelihood>(RetrospectiveLogit.Fit(spec, cancellationToken: Token).Value);
    }

    [Fact]
    public void C37TwoClassesAgreeWithGroupedLogisticIncludingCovarianceAndConstants()
    {
        var spec = Example([[4, 6], [7, 13], [8, 4], [1, 0]], [-2, 0, 1, 1.5]);
        var binary = BinaryComparison.Pool(spec, [0], [1], Token).GetFitOrThrow();
        var nominal = MultinomialLogit.Fit(spec, 1, cancellationToken: Token).GetFitOrThrow();
        var ordinal = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        foreach (var fit in new[] { nominal, ordinal })
        {
            // The ordinal model subtracts the slope, so a positive one favors the second class.
            double[] signs = [1, fit == ordinal ? -1 : 1];
            Near(binary.LogLikelihood, fit.LogLikelihood);
            Near(binary.Deviance, fit.Deviance);
            Assert.Equal(binary.DegreesOfFreedom, fit.DegreesOfFreedom);
            for (var j = 0; j < 2; j++)
            {
                Near(signs[j] * binary.Coefficients[j], fit.Coefficients[j]);
                for (var h = 0; h < 2; h++)
                    Near(signs[j] * signs[h] * binary.Covariance[j, h], fit.Covariance[j, h]);
            }
        }
    }

    [Fact]
    public void C37ShiftingThePredictorPreservesSlopeAndContrastCovariance()
    {
        const double shift = 1_000_000;
        var spec = Example([[2, 3], [3, 2]], [shift, shift + 1]);
        var nominal = MultinomialLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        var ordinal = CumulativeLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        var adjacent = AdjacentLogit.Fit(spec, Token).GetFitOrThrow();
        // The two independent logits have variance 1/2 + 1/3 each. Their difference is the slope.
        const double variance = 5.0 / 6;
        foreach (var fit in new[] { nominal, ordinal, adjacent })
        {
            var sign = fit == ordinal ? -1 : 1;
            Near(2 * variance, fit.Covariance[1, 1]);
            Near(-sign * (2 * shift + 1) * variance, fit.Covariance[0, 1]);
            Near(((shift + 1) * (shift + 1) + shift * shift) * variance, fit.Covariance[0, 0]);
            Near(sign * (2 * shift + 1) / variance, fit.Information[0, 1]);
            Near((2 * shift + 1) * Math.Log(1.5), Math.Abs(fit.Coefficients[0]));
            var odds = fit.LogOdds(spec.Design, 1, 0);
            AllNear([Math.Log(1.5), -Math.Log(1.5)], odds.Values);
            Near(variance, odds.Covariance[0, 0]);
            Near(0, odds.Covariance[0, 1]);
            Near(variance, odds.Covariance[1, 1]);
        }

        var retrospective = RetrospectiveLogit.Fit(spec, cancellationToken: Token).GetFitOrThrow();
        var ratios = retrospective.PopulationContrast(spec.Design, 1, 0);
        Near(variance - 0.4, ratios.Covariance[0, 0]);
        Near(-0.4, ratios.Covariance[0, 1]);

        // The intercept can come after the slope, or be absent in a restricted class.
        var reversed = MultinomialLogit.Fit(spec, 0, [[], [1, 0]], Token).GetFitOrThrow();
        Near(2 * variance, reversed.Covariance[0, 0]);
        var restricted = Example([[2, 1], [4, 1]], [1, 2]);
        var slopeOnly = MultinomialLogit.Fit(restricted, 1, [[1], []], Token).GetFitOrThrow();
        Near(Math.Log(2), slopeOnly.Coefficients[0]);
    }

    [Fact]
    public void C15MissingTrialsHaveNoWeightAndPredictionsCanHaveLargeLogits()
    {
        var spec = Example([[2, 3, 5], [0, 0, 0], [8, 3, 5]], [0, 99, 1]);
        int[][] selected = [[0, 1], [0], []];
        var fit = MultinomialLogit.Fit(spec, 2, selected, Token).GetFitOrThrow();
        selected[0][0] = 1;
        Assert.Equal(1, fit.DegreesOfFreedom);
        Assert.Equal(3, fit.Rank);
        AllNear([Math.Log(0.4), Math.Log(4), Math.Log(0.6)], fit.Coefficients);
        var next = At(spec, 0.5, 1000, -1000);
        AllNear([4.0 / 12, 3.0 / 12, 5.0 / 12, 1, 0, 0, 0, 3.0 / 8, 5.0 / 8], fit.Predict(next));
        Near(1000 * Math.Log(4) + Math.Log(0.4), fit.LogOdds(next, 0, 2).Values[1]);
        Assert.Throws<ArgumentException>(() => fit.Predict(Example([[2, 3, 5]], [0]).Design));
        Assert.Throws<ArgumentException>(() => MultinomialLogit.Fit(spec, 2, [[1, 1], [0], []], Token));
    }

    [Fact]
    public void C31ASparseFitWithADifferentPredictorInEachClassMatchesSixtyDigitArithmetic()
    {
        // Nine profiles have one trial, two have more and one has none.
        double[] x = [-1.5, -1.1, -0.8, -0.4, -0.1, 0.2, 0.5, 0.7, 1, 1.3, 1.6, 2];
        double[] z = [0.3, -1.2, 0.9, 1.4, -0.5, -0.9, 0.1, 1.1, -1.6, 0.6, -0.2, 0.8];
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("z", z).Build();
        var response = Response.Multinomial([[1, 0, 0], [0, 1, 0], [0, 0, 1], [1, 0, 0], [0, 0, 0], [0, 1, 0],
            [1, 1, 0], [0, 0, 1], [0, 1, 0], [0, 1, 2], [1, 0, 0], [0, 0, 1]]);
        var spec = CategoricalResponseSpec.Create(IpfTests.Axis("choice", 3), response, design);
        var fit = MultinomialLogit.Fit(spec, 2, [[0, 1], [0, 2], []], Token).GetFitOrThrow();

        Assert.Equal(18, fit.DegreesOfFreedom);
        Near(14.889202094981385, fit.Deviance);
        Near(-8.9486784442669667, fit.LogLikelihood);
        AllNear([0.12033393442288937, -0.74320028618522343, 0.33937960720132281, -2.6941703458308354], fit.Coefficients);
        double[][] covariance =
        [
            [0.57799963728925202, -0.17060612678253254, 0.22592406072694222, -0.083621146309827029],
            [-0.17060612678253254, 0.42323985103730584, -0.028837235438479161, 0.095628618499323983],
            [0.22592406072694222, -0.028837235438479161, 0.75915290339192766, -0.31050583705647978],
            [-0.083621146309827029, 0.095628618499323983, -0.31050583705647978, 1.8881078375350777],
        ];
        for (var i = 0; i < 4; i++)
            for (var j = 0; j < 4; j++)
                Near(covariance[i][j], fit.Covariance[i, j]);

        // Neither new row is a training profile.
        var next = design.Schema.Transform(DataFrame.Create(Series.Create([0.4, -2], name: "x"),
            Series.Create([-0.3, 1.5], name: "z")));
        AllNear([0.16794978254559536, 0.6315909239232838, 0.20045929353112084,
            0.82953805066347104, 0.0041052168283051752, 0.16635673250822379], fit.Predict(next));
        var odds = fit.LogOdds(next, 0, 1);
        AllNear([-1.3245768910017734, 5.3086104183382665], odds.Values);
        Near(1.1686190705840079, odds.Covariance[0, 0]);
        Near(-0.46312173343802107, odds.Covariance[0, 1]);
        Near(7.2866996619626426, odds.Covariance[1, 1]);
    }

    [Fact]
    public void AnAbsentClassCanHaveAFiniteMaximumWithoutAFreeIntercept()
    {
        var spec = WithoutIntercept([[1, 0], [1, 0]], [-1, 1]);
        var nominal = MultinomialLogit.Fit(spec, 1, cancellationToken: Token).GetFitOrThrow();
        var binary = BinaryComparison.Pool(spec, [0], [1], Token).GetFitOrThrow();
        // The two observations contribute opposite scores at zero and information 1/4 each.
        Near(0, nominal.Coefficients[0]);
        Near(0, binary.Coefficients[0]);
        Near(2, nominal.Covariance[0, 0]);
        Near(2, binary.Covariance[0, 0]);
        var constrained = Example([[1, 0], [1, 0]], [-1, 1]);
        var restricted = MultinomialLogit.Fit(constrained, 0, [[], [1]], Token).GetFitOrThrow();
        Near(0, restricted.Coefficients[0]);
        Assert.IsType<Separated>(BinaryComparison.Pool(constrained, [0], [1], Token).Value);
        var oneSide = WithoutIntercept([[1, 0], [1, 0]], [1, 2]);
        Assert.IsType<Separated>(MultinomialLogit.Fit(oneSide, 1, cancellationToken: Token).Value);
    }

    [Fact]
    public void AShortRowCanOpposeAnOtherwiseSeparatingDirection()
    {
        var spec = WithoutIntercept([[1, 0], [0, 1_000_000_000]], [1e13, 1]);
        var binary = BinaryComparison.Pool(spec, [0], [1], Token).GetFitOrThrow();
        foreach (var reference in new[] { 0, 1 })
        {
            var nominal = MultinomialLogit.Fit(spec, reference, cancellationToken: Token).GetFitOrThrow();
            var sign = reference == 1 ? 1 : -1;
            Near(1e13 * binary.Coefficients[0], sign * 1e13 * nominal.Coefficients[0]);
            Near(1e26 * binary.Covariance[0, 0], 1e26 * nominal.Covariance[0, 0]);
        }
    }

    private static CategoricalResponseSpec WithoutIntercept(int[][] counts, double[] x) =>
        CategoricalResponseSpec.Create(IpfTests.Axis("choice", counts[0].Length), Response.Multinomial(counts),
            new DesignMatrixBuilder().Continuous<double>("x", x).Build());

    [Fact]
    public void C31MissingClassesSeparationAndAliasesGiveNoEstimates()
    {
        var absent = Example([[4, 0, 3], [1, 0, 5]]);
        Assert.IsType<Separated>(MultinomialLogit.Fit(absent, cancellationToken: Token).Value);
        Assert.IsType<Separated>(CumulativeLogit.Fit(absent, cancellationToken: Token).Value);
        Assert.IsType<Separated>(RetrospectiveLogit.Fit(absent, cancellationToken: Token).Value);
        var singles = OneVsRest.Fit(absent, Token);
        Assert.IsType<Separated>(singles[1].Value);
        Assert.IsType<BinomialFit>(singles[2].Value);
        Assert.IsType<Separated>(ContinuationRatio.Fit(absent, [0, 1, 2], Token).Value);
        var separated = Example([[1, 0, 0], [0, 2, 3]], [-1, 1]);
        Assert.IsType<Separated>(MultinomialLogit.Fit(separated, cancellationToken: Token).Value);
        var alias = Example([[1, 2, 3], [2, 4, 6]], [1, 1]);
        Assert.IsType<RankDeficient>(MultinomialLogit.Fit(alias, cancellationToken: Token).Value);
        Assert.Throws<OperationCanceledException>(() =>
            MultinomialLogit.Fit(absent, cancellationToken: new CancellationToken(true)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void C31AClassMissingFromOneProfileGivesNoEstimates(int reference)
    {
        // The intercept and slope let the two profiles vary independently. At x = 0, the last class's
        // probability approaches zero as its log odds against either observed class tend to negative infinity.
        // The solver may report this as separation or as a failure to converge, but never as a fit.
        var spec = Example([[5, 2, 0], [3, 4, 6]], [0, 1]);
        var result = MultinomialLogit.Fit(spec, reference, cancellationToken: Token);
        Assert.True(result.Value is Separated or NotConverged, $"Found {result.Value}.");
        // One trial of that class at x = 0 makes the maximum finite.
        var observed = Example([[5, 2, 1], [3, 4, 6]], [0, 1]);
        var fit = MultinomialLogit.Fit(observed, reference, cancellationToken: Token).GetFitOrThrow();
        AllNear([5.0 / 8, 2.0 / 8, 1.0 / 8, 3.0 / 13, 4.0 / 13, 6.0 / 13], fit.Predict(observed.Design));
    }

    [Fact]
    public void C16SharedAdjacentSlopesAndEmptyRiskSets()
    {
        var spec = Example([[1, 1, 1], [4, 2, 1], [16, 4, 1]], [0, 1, 2]);
        var adjacent = AdjacentLogit.Fit(spec, Token).GetFitOrThrow();
        AllNear([0, 0, Math.Log(2)], adjacent.Coefficients);
        Near(0, adjacent.Deviance);
        var target = At(spec, 3);
        AllNear([64.0 / 73, 8.0 / 73, 1.0 / 73], adjacent.Predict(target));
        var sparse = Example([[0, 0, 3], [1, 2, 2], [2, 3, 0]]);
        var sequential = ContinuationRatio.Fit(sparse, [2, 0, 1], Token).GetFitOrThrow();
        Assert.Equal(2, sequential.Stages[1].ObservationCount);
        AllNear([3.0 / 13, 5.0 / 13, 5.0 / 13], sequential.Predict(sparse.Design).AsSpan(0, 3));
        Assert.Throws<ArgumentException>(() => ContinuationRatio.Fit(spec, [0, 0, 2], Token));
        Assert.Throws<ArgumentException>(() => BinaryComparison.Pool(spec, [0, 1], [1, 2], Token));
    }
}
