// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.GskTransformTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CategoricalWlsTests
{
    private static readonly long[] Responses = [9, 21, 4, 7, 5, 8, 12, 10];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<SamplingKind, bool> PlansAndCodings
    {
        get
        {
            var data = new TheoryData<SamplingKind, bool>();
            foreach (var kind in Enum.GetValues<SamplingKind>())
            {
                data.Add(kind, false);
                data.Add(kind, true);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void C36ObservedCountsGiveAClosedFormSumOfSquares(SamplingKind kind, bool sum)
    {
        var (table, a, b, c) = Table(Responses);
        var spec = Spec(table, Plan(kind, a, b), Generator.Of(a, b), Generator.Of(c));
        var fit = Fit(spec, Coding(sum));

        // The four log odds of c have one value under the model. Weight each by the reciprocal of its variance.
        Near([3.1860403753103447, 0.36382120776112691], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal((5, 3), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal(5 - (kind == SamplingKind.Poisson ? 0 : kind == SamplingKind.Multinomial ? 1 : 4), fit.ParameterCount);
        Assert.Equal(WlsReference.ObservedCounts, fit.Reference);
        Assert.Null(fit.Larger);
        Assert.Same(spec, fit.Spec);
        Near([9, 21, 4, 7, 5, 8, 12, 10], fit.Weights);
        Near([.. Responses.Select(count => Math.Log(count))], fit.Response);
        double[] means = [12.179129123697303, 18.446597409086873, 4.3851472586690079, 6.6417758805788463, 5.1716417630028532,
            7.833006167946178, 9.1460844978806204, 13.852725994473778];
        Near(means, fit.FittedCounts);
        Near([.. means.Select(mean => Math.Log(mean))], fit.FittedValues);
        Near([-0.90749754561535475, 0.59409659939557192, -0.18385769301006958, 0.13898335209448646, -0.075472395567292035,
            0.059666167615459655, 0.9407834387819553, -1.0305766222963149], fit.Residuals);

        // The log odds of c does not depend on a fixed total. The log mean of a cell does.
        var odds = fit.Estimate(fit.Basis.CreateContrast([0, 1], [1, -1]))[0];
        Near([-0.41515617199893945, 0.23989078229074479], [odds.Estimate, odds.StandardError]);
        var log = fit.Estimate(fit.Basis.CreateContrast([0], [1]))[0];
        Near(Math.Log(means[0]), log.Estimate);
        Near(kind switch
        {
            SamplingKind.Poisson => 0.24805574206836139,
            SamplingKind.Multinomial => 0.21994034744958309,
            _ => 0.16792354760352136
        }, log.StandardError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C36TheDifferenceBetweenSumsOfSquaresTestsASmallerModel(bool sum)
    {
        var (table, a, b, c) = Table(Responses);
        var full = Fit(Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c)), Coding(sum));

        // Neither the interaction of a and b nor c enters. A comparison does not need one coding.
        var reduced = Fit(Spec(table, SamplingPlan.FixedTotal, Generator.Of(a), Generator.Of(b)));
        Near([15.938859698622858, 0.0070208174942366508], [reduced.SumOfSquares, reduced.PValue]);
        Assert.Equal((3, 5), (reduced.Rank, reduced.DegreesOfFreedom));
        Check(CategoricalWls.Compare(reduced, full), 2, 12.752819323312513, 0.001701219960175126);
    }

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void TheSumOfSquaresIsTheWaldStatisticOfTheSaturatedFit(SamplingKind kind, bool sum)
    {
        var (table, a, b, c) = Table(Responses);
        var saturated = TableComparisonTests.Fit(table, Plan(kind, a), [Generator.Of(a, b, c)]);
        var equations = saturated.Basis.CreateContrast([0, 1, 2, 3, 4, 5, 6, 7],
            [1, -1, -1, 1, 0, 0, 0, 0, 1, -1, 0, 0, -1, 1, 0, 0, 1, -1, 0, 0, 0, 0, -1, 1]).EqualTo();
        var wald = SamplingInference.From(saturated, Token).WaldTest(equations);
        var fit = Fit(Spec(table, Plan(kind, a), Generator.Of(a, b), Generator.Of(c)), Coding(sum));
        Near(3.1860403753103447, wald.Statistic);
        Near(wald.Statistic, fit.SumOfSquares);
    }

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void C36ALargerModelSuppliesCountsForAnEmptyCell(SamplingKind kind, bool sum)
    {
        // The last cell is empty. Independence of a and c within b gives every cell a positive mean.
        var (table, a, b, c) = Table([9, 21, 4, 7, 5, 8, 12, 0]);
        var plan = Plan(kind, b);
        var larger = TableComparisonTests.Fit(table, plan, [Generator.Of(a, b), Generator.Of(b, c)],
            sum ? CodingOptions.Sum : CodingOptions.Treatment);
        var small = Spec(table, plan, Generator.Of(a, b), Generator.Of(c));
        Refuse("spec", "Cell 7 has a count of zero, so it has no log. Fit a larger model by maximum likelihood and use FitWithin.",
            () => CategoricalWls.Fit(small));

        var fit = Within(larger, small);
        Near(larger.FittedCounts, fit.Weights);
        Near([7.7674654392704093, 0.0053195638773264414], [fit.SumOfSquares, fit.PValue]);
        Near([13.955453768144014, 17.031033819021147, 5.6000524576288737, 6.8342229768179054, 6.0473632995290726,
            7.3801146549091636, 6.109148135595135, 7.4555159747104422], fit.FittedCounts);
        Assert.Equal((5, 1), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal(WlsReference.LargerModel, fit.Reference);
        Assert.Same(larger, fit.Larger);

        var least = Within(larger, Spec(table, plan, Generator.Of(a), Generator.Of(b), Generator.Of(c)));
        Near([10.76363912619519, 0.0045994453304354767], [least.SumOfSquares, least.PValue]);
        Assert.Equal(2, least.DegreesOfFreedom);
        var odds = least.Estimate(least.Basis.CreateContrast([0, 1], [1, -1]))[0];
        Near([-0.1991668156005378, 0.2643373611455367], [odds.Estimate, odds.StandardError]);
        Check(CategoricalWls.Compare(least, fit), 1, 10.76363912619519 - 7.7674654392704093, null);

        // The larger fit alone gives the same tests.
        var inference = SamplingInference.From(larger, Token);
        var equal = larger.Basis.CreateContrast([0, 1, 2, 3], [1, -1, -1, 1]).EqualTo();
        Near(inference.WaldTest(equal).Statistic, fit.SumOfSquares);
        var both = larger.Basis.CreateContrast([0, 1, 2, 3, 4, 6], [1, -1, -1, 1, 0, 0, 1, 0, -1, 0, -1, 1]).EqualTo();
        Near(inference.WaldTest(both).Statistic, least.SumOfSquares);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C38AnOffsetEntersOnce(bool sum)
    {
        var (table, a, b, c) = Table(Responses);
        Generator[] terms = [Generator.Of(a, b), Generator.Of(c)];
        var plain = Fit(Spec(table, SamplingPlan.Poisson, terms), Coding(sum));

        // Twice the exposure in one cell takes log 2 from one of the four log odds.
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), SamplingPlan.Poisson,
            Offset.LogExposure([2, 1, 1, 1, 1, 1, 1, 1]));
        var fit = Fit(spec, Coding(sum));
        Near(8.8896852433690197, fit.SumOfSquares);
        Near(Math.Log(9), fit.Response[0]);
        Near(-0.66645654423382002, fit.Estimate(fit.Basis.CreateContrast([0, 1], [1, -1]))[0].Estimate);
        Near(16.593590810171779, fit.FittedCounts[0]);
        Refuse("reduced", "The two fits do not have the same offsets.", () => CategoricalWls.Compare(fit, plain));

        // One factor for all exposures changes only the intercept.
        var scaled = Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), SamplingPlan.Poisson,
            Offset.LogExposure(Enumerable.Repeat(5.0, 8).ToArray())), Coding(sum));
        Near(plain.FittedCounts, scaled.FittedCounts);
        for (var j = 0; j < plain.Rank; j++)
        {
            var before = plain.Estimate(Contrast.ForColumn(plain.ColumnRank.Schema.Columns[j]))[0];
            var after = scaled.Estimate(Contrast.ForColumn(scaled.ColumnRank.Schema.Columns[j]))[0];
            Near(before.Estimate - (j == 0 ? Math.Log(5) : 0), after.Estimate);
            Near(before.StandardError, after.StandardError);
        }
    }

    [Theory]
    [MemberData(nameof(PlansAndCodings))]
    public void C38ASaturatedFitHasTheVarianceOfTheCounts(SamplingKind kind, bool sum)
    {
        var (table, a, b, c) = Table(Responses);
        var plan = Plan(kind, a, b);
        var fit = Fit(Spec(table, plan, Generator.Of(a, b, c)), Coding(sum));
        Near(0, fit.SumOfSquares);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(double.NaN, fit.PValue);
        int[] cells = [0, 1, 4, 5];
        double[] weights = [1, 0, 0, 0, 1, -1, -1, 1];
        var actual = fit.Estimate(fit.Basis.CreateContrast(cells, weights));
        var direct = GskTransform.LogCounts(plan.Apply(table), cells, weights);
        double total = kind switch { SamplingKind.Poisson => double.PositiveInfinity, SamplingKind.Multinomial => 76, _ => 30 };
        Near((1.0 / 9) - (1 / total), actual.Covariance[0, 0]);
        Near((1.0 / 9) + (1.0 / 21) + (1.0 / 5) + (1.0 / 8), actual.Covariance[1, 1]);
        for (var i = 0; i < 2; i++)
        {
            Near(direct.Values[i], actual.Values[i]);
            Near(direct.Covariance[i, 0], actual.Covariance[i, 0]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C38ADependentColumnDoesNotChangeTheFit(bool sum)
    {
        // Two impossible cells make one column repeat others.
        var h = TableAxis.Create<int>("h", [0, 1]);
        var s = TableAxis.Create<int>("s", [0, 1]);
        var level = TableAxis.Create<int>("level", [0, 1, 2, 3]);
        var support = Enumerable.Range(0, 16).Select(cell => cell is not (3 or 7)).ToArray();
        var table = CountTable.Create([h, s, level], [12, 7, 9, 0, 15, 11, 6, 0, 8, 14, 10, 5, 13, 9, 17, 7], CellMask.Create(support));
        var fit = Fit(Spec(table, SamplingPlan.FixedTotal, Generator.Of(h, s), Generator.Of(h, level),
            Generator.Of(s, level)), Coding(sum));
        Near([4.0484871468077311, 0.13209372461306422], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal((12, 2, 11), (fit.Rank, fit.DegreesOfFreedom, fit.ParameterCount));
        Assert.Single(fit.ColumnRank.AliasedColumns);
        Near([11.54345174810265, 9.8399262143491742, 7.2723493890672146, 0, 15.472756906295755, 8.856832831022676,
            8.2604348625827495, 0, 8.479267144230646, 11.808130243402864, 12.114653479102581, 5, 12.542774374395554,
            11.729271037182258, 15.1859670403262, 7], fit.FittedCounts);

        var ratio = fit.Estimate(fit.Basis.CreateContrast([0, 4, 8, 12], [1, -1, -1, 1]))[0];
        Near([0.098558197736962845, 0.36432280581169501], [ratio.Estimate, ratio.StandardError]);
        var alias = Contrast.ForColumn(Assert.Single(fit.ColumnRank.AliasedColumns));
        Refuse("contrast", "The design cannot determine row 0 of the contrast.", () => fit.Estimate(alias));
    }

    [Fact]
    public void AnEmptyProfileDoesNotChangeTheFit()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var kept = TableAxis.Create<int>("kept", [0, 2]);
        var whole = Fit(Spec(CountTable.Create([a, b], [14, 9, 3, 0, 0, 0, 8, 12, 7]), SamplingPlan.FixedBy(a),
            Generator.Of(a), Generator.Of(b)));
        var active = Fit(Spec(CountTable.Create([kept, b], [14, 9, 3, 8, 12, 7]), SamplingPlan.FixedBy(kept),
            Generator.Of(kept), Generator.Of(b)));
        Near(active.SumOfSquares, whole.SumOfSquares);
        Assert.Equal((4, 2, 2), (whole.Rank, whole.DegreesOfFreedom, whole.ParameterCount));
        Assert.Equal((4, 2, 2), (active.Rank, active.DegreesOfFreedom, active.ParameterCount));
        Near(active.FittedCounts[..3], whole.FittedCounts[..3]);
        Near([0, 0, 0], whole.FittedCounts[3..6]);
        Near(active.FittedCounts[3..], whole.FittedCounts[6..]);
    }

    [Fact]
    public void C36ALinearModelForProportionsHasOneResidualContrast()
    {
        // The share of severe outcomes in four profiles, with an effect for each of two factors and no interaction.
        var shares = GskTransform.Proportions(Injuries(SamplingKind.ProductMultinomial), [1, 3, 5, 7],
            [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        var design = new DesignMatrixBuilder(4).Intercept().Continuous<double>("a", [0, 0, 1, 1])
            .Continuous<double>("b", [0, 1, 0, 1]).Build();
        var fit = CategoricalWls.Fit(shares, design).GetFitOrThrow();
        Near([0.67623863681863587, 0.41088495282648479], [fit.SumOfSquares, fit.PValue]);
        Near([9.0 / 55, 29.0 / 63, 19.0 / 51, 37.0 / 65], fit.Response);
        double[] errors = [0.049883410274218678, 0.062795371384924019, 0.067701224769104617, 0.06142000433230403];
        Near([.. errors.Select(error => 1 / (error * error))], fit.Weights);
        Assert.Equal((3, 1), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal(WlsReference.Functions, fit.Reference);
        var estimates = fit.Estimate(Contrast.Stack([.. fit.ColumnRank.Schema.Columns.Select(Contrast.ForColumn)]));
        Near([0.18046368887447336, 0.16109002909269049, 0.25318775867097612], estimates.Values);
        Near([0.045493168294410834, 0.060744241256343841, 0.060284921133800536],
            [estimates[0].StandardError, estimates[1].StandardError, estimates[2].StandardError]);
    }

    [Fact]
    public void C36MeanScoresFollowALineAcrossGroups()
    {
        var scores = GskTransform.Proportions(Scores(), [0, 1, 2, 3, 4, 5, 6, 7, 8],
            [1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3]);
        var line = CategoricalWls.Fit(scores, Design(3, "x", [0, 1, 2])).GetFitOrThrow();
        Near([0.54283984409657317, 0.46125818012443322], [line.SumOfSquares, line.PValue]);
        var slope = line.Estimate(Contrast.ForColumn(line.ColumnRank.Schema.Columns[1]))[0];
        Near([0.51822159193185628, 0.081256215719302132], [slope.Estimate, slope.StandardError]);

        // With one mean for all groups, the difference between the sums of squares is the squared ratio of the slope.
        var level = CategoricalWls.Fit(scores, new DesignMatrixBuilder(3).Intercept().Build()).GetFitOrThrow();
        Check(CategoricalWls.Compare(level, line), 1, slope.Statistic * slope.Statistic, slope.PValue);
        Near(level.SumOfSquares - line.SumOfSquares, slope.Statistic * slope.Statistic);

        // The same numbers in another object can come from other people.
        var again = GskTransform.Proportions(Scores(), [0, 1, 2, 3, 4, 5, 6, 7, 8],
            [1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3]);
        Assert.True(again.Values.SequenceEqual(scores.Values));
        Refuse("reduced", "The two fits do not have the same source.", () => CategoricalWls.Compare(level,
            CategoricalWls.Fit(again, Design(3, "x", [0, 1, 2])).GetFitOrThrow()));
    }

    [Fact]
    public void TheUnitsOfAPredictorDoNotMatter()
    {
        var scores = GskTransform.Proportions(Scores(), [0, 1, 2, 3, 4, 5, 6, 7, 8],
            [1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3]);
        foreach (var unit in new[] { 1e-20, 1e20 })
        {
            var line = CategoricalWls.Fit(scores, Design(3, "x", [0, unit, 2 * unit])).GetFitOrThrow();
            var slope = line.Estimate(Contrast.ForColumn(line.ColumnRank.Schema.Columns[1]))[0];
            Near(0.54283984409657317, line.SumOfSquares);
            Near(0.51822159193185628, slope.Estimate * unit);
            Near(0.081256215719302132, slope.StandardError * unit);
        }
    }

    [Fact]
    public void FunctionsMustBeIndependentAndHaveAVariance()
    {
        var line = Design(2, "x", [0, 1]);
        var same = GskTransform.Proportions(Scores(), [0, 1], [1, 0, 0, 1]);
        Refuse("functions", "Functions 0 and 1 are correlated.", () => CategoricalWls.Fit(same, line));
        var none = GskTransform.Proportions(Scores(), [0, 6], [1, 0, 0, 1]);
        Refuse("functions", "Function 1 has a variance of 0, which gives no weight.", () => CategoricalWls.Fit(none, line));
        var some = GskTransform.Proportions(Scores(), [0, 7], [1, 0, 0, 1]);
        Assert.Equal(0, CategoricalWls.Fit(some, line).GetFitOrThrow().DegreesOfFreedom);
        Refuse("design", "Expected 2 rows, one for each function.", () => CategoricalWls.Fit(some, Design(3, "x", [0, 1, 2])));
        Refuse("design", "The design has missing values.", () => CategoricalWls.Fit(some, Design(2, "x", [0, double.NaN])));
    }

    [Fact]
    public void ACoefficientThatTheDesignCannotDetermineIsRefused()
    {
        var shares = GskTransform.Proportions(Injuries(SamplingKind.ProductMultinomial), [1, 3, 5, 7],
            [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        var fit = CategoricalWls.Fit(shares, new DesignMatrixBuilder(4).Intercept().Continuous<double>("low", [1, 1, 0, 0])
            .Continuous<double>("high", [0, 0, 1, 1]).Build()).GetFitOrThrow();
        var schema = fit.ColumnRank.Schema;
        Assert.Equal((2, 2), (fit.Rank, fit.DegreesOfFreedom));
        Refuse("contrast", "The design cannot determine row 0 of the contrast.",
            () => fit.Estimate(Contrast.ForColumn(schema.Columns[1])));
        Refuse("contrast", "Use the schema of ColumnRank.",
            () => fit.Estimate(Contrast.ForColumn(Design(4, "x", [0, 1, 2, 3]).Schema.Columns[0])));

        // The mean of a group and the difference between two groups do not depend on which column was left out.
        var weights = fit.Weights;
        var first = ((weights[0] * 9 / 55) + (weights[1] * 29 / 63)) / (weights[0] + weights[1]);
        var second = ((weights[2] * 19 / 51) + (weights[3] * 37 / 65)) / (weights[2] + weights[3]);
        var estimates = fit.Estimate(Contrast.Stack(Contrast.Linear(schema, [1, 1, 0]), Contrast.Linear(schema, [0, -1, 1])));
        Near([first, second - first], estimates.Values);
        Near(1 / (weights[0] + weights[1]), estimates.Covariance[0, 0]);
        Near(-1 / (weights[0] + weights[1]), estimates.Covariance[0, 1]);
    }

    [Fact]
    public void ComparisonsNeedOneExperimentAndNestedModels()
    {
        var (table, a, b, c) = Table(Responses);
        TableWlsFit Of(CountTable counts, SamplingPlan plan, params Generator[] terms) => Fit(Spec(counts, plan, terms));
        var full = Of(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c));
        var other = Of(table, SamplingPlan.FixedTotal, Generator.Of(a, c));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(other, full));
        Refuse("reduced", "The first fit does not have fewer parameters", () => CategoricalWls.Compare(full, full));
        Refuse("reduced", "The two fits do not have the same sampling plan.",
            () => CategoricalWls.Compare(Of(table, SamplingPlan.Poisson, Generator.Of(a)), full));
        Refuse("reduced", "The two fits do not have the same counts.",
            () => CategoricalWls.Compare(Of(CountTable.Create([a, b, c], [9, 21, 4, 7, 5, 8, 12, 11]), SamplingPlan.FixedTotal,
                Generator.Of(a)), full));

        // The same table with weights from a larger model has other responses. A second fit of that model has almost the same.
        TableFit Larger() => TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b), Generator.Of(b, c)]);
        var larger = Larger();
        var within = Within(larger, Spec(table, SamplingPlan.FixedTotal, Generator.Of(a)));
        Refuse("reduced", "The two fits do not have the same source.", () => CategoricalWls.Compare(within, full));
        var small = Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c));
        Assert.Equal(3, CategoricalWls.Compare(within, Within(larger, small)).NumeratorDegreesOfFreedom);
        Refuse("reduced", "The two fits do not have the same source.",
            () => CategoricalWls.Compare(within, Within(Larger(), small)));
        Assert.Throws<ArgumentNullException>("reduced", () => CategoricalWls.Compare(null!, full));
        Assert.Throws<ArgumentNullException>("full", () => CategoricalWls.Compare(full, null!));
    }

    [Fact]
    public void TheLargerModelMustContainTheNewOne()
    {
        var (table, a, b, c) = Table(Responses);
        var larger = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b), Generator.Of(c)]);
        LogLinearSpec Of(SamplingPlan plan, params Generator[] terms) => Spec(table, plan, terms);
        Refuse("spec", "The larger model does not contain the new one.",
            () => CategoricalWls.FitWithin(larger, Of(SamplingPlan.FixedTotal, Generator.Of(a, c)), Token));
        Refuse("spec", "The new model does not have fewer parameters than the larger one.",
            () => CategoricalWls.FitWithin(larger, larger.Spec, Token));
        Refuse("spec", "The two fits do not have the same sampling plan.",
            () => CategoricalWls.FitWithin(larger, Of(SamplingPlan.Poisson, Generator.Of(a)), Token));

        // An odds ratio of one leaves the model without an interaction, which contains the main effects. An odds ratio of two
        // leaves a model that contains neither.
        var interaction = larger.Basis.CreateContrast([0, 2, 4, 6], [1, -1, -1, 1]);
        TableFit Restrict(double target) => Assert.IsType<TableFitResult.Regular>(
            LogLinear.FitRestricted(larger, interaction.EqualTo([target]), Token)).Fit;
        var main = Of(SamplingPlan.FixedTotal, Generator.Of(a), Generator.Of(b));
        var restricted = Within(Restrict(0), main);
        var same = Within(TableComparisonTests.Fit(table, SamplingPlan.FixedTotal,
            [Generator.Of(a), Generator.Of(b), Generator.Of(c)]), main);
        Near(same.SumOfSquares, restricted.SumOfSquares);
        Assert.Equal(1, restricted.DegreesOfFreedom);
        var two = Restrict(Math.Log(2));
        Refuse("spec", "The larger model does not contain the new one.", () => CategoricalWls.FitWithin(two, main, Token));
    }

    [Fact]
    public void ControlsAndArgumentsAreChecked()
    {
        var (table, a, b, c) = Table(Responses);
        var spec = Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c));
        var bytes = TableWorkspace.Estimate(spec)!.Value;
        var controls = new LogLinearOptions { MaxWorkspaceBytes = bytes, Counts = new CountFitOptions { RankTolerance = 2e-12 } };
        Assert.Equal(2e-12, Fit(spec, controls).ColumnRank.Tolerance);

        // The larger fit passes its controls on.
        var larger = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec, controls, Token)).Fit;
        var small = Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b));
        Assert.Equal(2e-12, Within(larger, small).ColumnRank.Tolerance);
        Assert.Equal(DesignRank.DefaultTolerance, CategoricalWls.Fit(spec).GetFitOrThrow().ColumnRank.Tolerance);
        Assert.Throws<ArgumentOutOfRangeException>("MaxWorkspaceBytes",
            () => CategoricalWls.Fit(spec, new LogLinearOptions { MaxWorkspaceBytes = 0 }, Token));

        Assert.Throws<ArgumentNullException>("spec", () => CategoricalWls.Fit(null!));
        Assert.Throws<ArgumentNullException>("options", () => CategoricalWls.Fit(spec, null!, Token));
        Assert.Throws<ArgumentNullException>("larger", () => CategoricalWls.FitWithin(null!, spec, Token));
        Assert.Throws<ArgumentNullException>("functions", () => CategoricalWls.Fit(null!, Design(1, "x", [1])));
    }

    [Fact]
    public void AValidExperimentWithoutAFitGivesItsReason()
    {
        var (table, a, b, c) = Table(Responses);
        var spec = Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c));
        var bytes = TableWorkspace.Estimate(spec)!.Value;
        var limit = new LogLinearOptions { MaxWorkspaceBytes = bytes - 1 };
        var failure = Fail(TableFitError.WorkspaceLimit, CategoricalWls.Fit(spec, limit, Token),
            FormattableString.Invariant($"It needs about {bytes} bytes. MaxWorkspaceBytes is {bytes - 1}."));
        Assert.Equal((spec, limit, bytes), (failure.Spec, failure.Options, failure.EstimatedWorkspaceBytes));
        Assert.Null(failure.Basis);

        var empty = Spec(CountTable.Create([a, b, c], new long[8]), SamplingPlan.FixedBy(a), Generator.Of(a, b));
        Fail(TableFitError.EmptySupport, CategoricalWls.Fit(empty), "The table has no active cell.");

        // This tolerance leaves only the intercept, which does not contain the two totals.
        var coarse = new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 0.9 } };
        failure = Fail(TableFitError.RankDeficient,
            CategoricalWls.Fit(Spec(table, SamplingPlan.FixedBy(a), Generator.Of(a), Generator.Of(b)), coarse, Token),
            "The rank tolerance or the weights leave too few independent columns.");
        Assert.Equal(1, failure.Basis!.ColumnRank.Rank);

        // One rate for both levels of b gives the count of one cell a log near 960 or -800, and the other one less than 500.
        foreach (var (cell, first, second, offset) in new[] { (1, 2, 1, 1440.0), (0, 1, 2, -1200.0) })
        {
            double[] offsets = [0, 0, 0, 0];
            offsets[cell] = offset;
            var exposures = LogLinearSpec.Create(CountTable.Create([a, b], [first, second, 1, 1]),
                GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson, Offset.Fixed(offsets));
            failure = Fail(TableFitError.InvalidSolution, CategoricalWls.Fit(exposures),
                "A fitted count is outside the range of a double.");
            Assert.Equal(cell, failure.Cell);
        }
    }

    [Fact]
    public void TheWorkspaceLimitAppliesBeforeAnArrayForTheCells()
    {
        var row = TableAxis.Create<int>("row", [0, 1, 2, 3]);
        var column = TableAxis.Create("column", [.. Enumerable.Range(0, 900)]);
        var table = CountTable.Create([row, column], [.. Enumerable.Repeat(1L, 3600)]);
        var one = Spec(table, SamplingPlan.Poisson, Generator.Of(row));
        var both = Spec(table, SamplingPlan.Poisson, Generator.Of(row), Generator.Of(column));
        var limit = new LogLinearOptions { MaxWorkspaceBytes = TableWorkspace.Estimate(one)!.Value };
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(one, limit, Token)).Fit;

        // One number for each cell takes 28,800 bytes.
        foreach (var call in new Func<TableWlsResult>[] { () => CategoricalWls.Fit(both, limit, Token),
            () => CategoricalWls.FitWithin(fit, both, Token) })
        {
            Assert.Equal(TableFitError.WorkspaceLimit, Assert.IsType<TableWlsResult.Failure>(call()).Error);
            Assert.InRange(AllocationCounter.Allocated(call), 0, 5_000);
        }
    }

    [Fact]
    public void WeightsThatHideAColumnGiveAReason()
    {
        // The variances of the last two functions are 1e60 times the others, so the data hardly depend on the slope.
        var functions = GskTransform.Delta(Scores(), [0, 1, 3, 4, 6, 7], [1, 2, 3], [1, 0, 0, 0, 0, 0, 0, 0, 1e30, 0, 0, 0,
            0, 0, 0, 0, 0, 1e30]);
        var result = CategoricalWls.Fit(functions, Design(3, "x", [1, 0, 2]));
        Assert.Null(Assert.IsType<RankDeficient>(result.Value).AliasedColumn);
        Assert.Throws<InvalidOperationException>(() => result.GetFitOrThrow());

        // A sum of squares near 1e310 is not a number that a fit can report.
        var large = GskTransform.Delta(Scores(), [1, 4, 7], [0, 1e5, 0], [1e-151, 0, 0, 0, 1e-151, 0, 0, 0, 1e-151]);
        Assert.Throws<OverflowException>(() => CategoricalWls.Fit(large, Design(3, "x", [0, 1, 2])));
    }

    [Fact]
    public void ACanceledFitStops()
    {
        var (table, a, b, c) = Table(Responses);
        var spec = Spec(table, SamplingPlan.FixedTotal, Generator.Of(a, b), Generator.Of(c));
        var larger = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b, c)]);
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(
            () => CategoricalWls.Fit(spec, new LogLinearOptions(), source.Token)).CancellationToken);
        Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(
            () => CategoricalWls.FitWithin(larger, spec, source.Token)).CancellationToken);
    }

    internal static DesignMatrix Design(int rows, string name, double[] values) =>
        new DesignMatrixBuilder(rows).Intercept().Continuous<double>(name, values).Build();

    internal static void Near(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            LogLinearTests.Near(expected[i], actual[i]);
    }

    private static void Near(double expected, double actual) => LogLinearTests.Near(expected, actual);

    internal static void Check(WaldTestResult test, int df, double statistic, double? probability)
    {
        Near(statistic, test.Statistic);
        Assert.Equal(df, test.NumeratorDegreesOfFreedom);
        Assert.Null(test.DenominatorDegreesOfFreedom);
        if (probability is double value)
            Near(value, test.PValue);
    }

    private static TableWlsFit Fit(LogLinearSpec spec, LogLinearOptions? options = null) =>
        CategoricalWls.Fit(spec, options ?? new LogLinearOptions(), Token).GetFitOrThrow();

    private static TableWlsFit Within(TableFit larger, LogLinearSpec spec) =>
        CategoricalWls.FitWithin(larger, spec, Token).GetFitOrThrow();

    private static TableWlsResult.Failure Fail(TableFitError error, TableWlsResult result, string reason)
    {
        var failure = Assert.IsType<TableWlsResult.Failure>(result);
        Assert.Equal(error, failure.Error);
        Assert.Equal("The model was not fitted. " + reason,
            Assert.Throws<InvalidOperationException>(() => result.GetFitOrThrow()).Message);
        return failure;
    }

    private static LogLinearOptions Coding(bool sum) => new() { Coding = sum ? CodingOptions.Sum : CodingOptions.Treatment };

    private static LogLinearSpec Spec(CountTable table, SamplingPlan plan, params Generator[] terms) =>
        LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), plan);

    // Three binary answers from each person, as in a trial in which each person takes three treatments.
    private static (CountTable Table, TableAxis A, TableAxis B, TableAxis C) Table(long[] counts)
    {
        var (a, b, c) = (TableAxis.Create<int>("a", [0, 1]), TableAxis.Create<int>("b", [0, 1]), TableAxis.Create<int>("c", [0, 1]));
        return (CountTable.Create([a, b, c], counts), a, b, c);
    }
}
