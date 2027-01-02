// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.TableComparisonTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ModelCriteriaTests
{
    private const double PearsonDispersion = 0.47122726487897435, DevianceDispersion = 0.47725258655906995;

    // Axes R, S, O and A with 2, 2, 3 and 6 levels, as in case C23.
    private static readonly long[] Counts =
    [
        32, 36, 43, 45, 37, 43, 13, 25, 28, 32, 27, 22, 16, 30, 34, 20, 22, 25, 43, 47, 41, 43, 35, 41,
        31, 30, 46, 37, 32, 27, 30, 31, 35, 34, 23, 26, 21, 28, 25, 30, 25, 21, 32, 34, 40, 34, 32, 30,
        17, 21, 28, 17, 22, 15, 19, 26, 23, 28, 23, 19, 37, 39, 58, 52, 37, 35, 18, 22, 29, 18, 23, 16
    ];

    // Each model has a closed form, so 60-digit arithmetic gives these numbers without the library.
    private static readonly Expected[] References =
    [
        new("[R][S][O][A]", 62, -17.463902611730137, 0, 0, [500.49861088296236, 488.98464658087595, 469.28652210293151],
            174.08220136759618, 171.22790989228888),
        new("[RO][SO][OA]", 48, -72.029285982305697, 0.77499913545421841, 0.70937388329503211,
            [445.9332275123868, 434.41926321030039, 414.72113873235595], 26.868690766122626, 26.226472716512828),
        new("[RSO][OA]", 45, -67.990608076551252, 0.79340906544346454, 0.71536360127766226,
            [449.97190541814125, 438.45794111605484, 418.75981663811039], 28.706533267130534, 28.116862523750046),
        new("[RSO][ROA]", 30, -45.682422403227902, 0.86560820278039833, 0.72225695241282322,
            [472.2800910914646, 460.76612678937819, 441.06800231143375], 42.383593361155137, 42)
    ];

    private static readonly TableAxis[] Axes = [.. new[] { ("R", 2), ("S", 2), ("O", 3), ("A", 6) }
        .Select(axis => TableAxis.Create<int>(axis.Item1, [.. Enumerable.Range(0, axis.Item2)]))];

    [Theory]
    [InlineData(SamplingKind.Poisson, false)]
    [InlineData(SamplingKind.Multinomial, true)]
    [InlineData(SamplingKind.ProductMultinomial, false)]
    [InlineData(SamplingKind.ProductMultinomial, true)]
    public void C23CriteriaHaveClosedForms(SamplingKind kind, bool sum)
    {
        var fits = References.Select(model => Fit(model.Name, kind, sum)).ToArray();
        for (var i = 0; i < fits.Length; i++)
        {
            var expected = References[i];
            var pearson = ModelCriteria.From(fits[i], fits[0], fits[^1], DispersionEstimator.Pearson);
            var deviance = ModelCriteria.From(fits[i], fits[0], fits[^1], DispersionEstimator.Deviance);
            Near(PearsonDispersion, pearson.Dispersion);
            Near(DevianceDispersion, deviance.Dispersion);
            Near(expected.PearsonCp, pearson.Cp);
            Near(expected.DevianceCp, deviance.Cp);
            Assert.Same(fits[i], pearson.Fit);
            Assert.Same(fits[0], pearson.Smallest);
            Assert.Same(fits[^1], pearson.Largest);
            Assert.Equal((DispersionEstimator.Pearson, DispersionEstimator.Deviance), (pearson.Estimator, deviance.Estimator));

            var plain = ModelCriteria.From(fits[i], fits[0]);
            Assert.True(double.IsNaN(plain.Dispersion) && double.IsNaN(plain.Cp));
            Assert.Null(plain.Largest);
            Assert.Null(plain.Estimator);
            foreach (var criteria in new[] { pearson, deviance, plain })
            {
                Near(expected.Aic[(int)kind], criteria.Aic);
                Near(expected.FromSaturated, criteria.AicFromSaturated);
                Near(expected.RSquared, criteria.RSquared);
                Near(expected.Adjusted, criteria.AdjustedRSquared);
            }

            Assert.Equal(expected.DegreesOfFreedom, fits[i].DegreesOfFreedom);
        }

        // The criteria do not agree. AIC and Cp prefer the second model here, and adjusted R² the largest one.
        var all = fits.Select(fit => ModelCriteria.From(fit, fits[0], fits[^1], DispersionEstimator.Pearson)).ToArray();
        Assert.Same(fits[1], all.MinBy(x => x.Aic)!.Fit);
        Assert.Same(fits[1], all.MinBy(x => x.Cp)!.Fit);
        Assert.Same(fits[3], all.MaxBy(x => x.AdjustedRSquared)!.Fit);
    }

    [Theory]
    [InlineData(SamplingKind.Poisson)]
    [InlineData(SamplingKind.Multinomial)]
    [InlineData(SamplingKind.ProductMultinomial)]
    public void ASaturatedModelIsTheOriginOfAicAndHasNoDispersion(SamplingKind kind)
    {
        var smallest = Fit("[R][S][O][A]", kind);
        var saturated = Fit("[RSOA]", kind);
        var criteria = ModelCriteria.From(saturated, smallest);
        Assert.InRange(criteria.AicFromSaturated, -1e-9, 1e-9);
        Near(1, criteria.RSquared);
        Assert.True(double.IsNaN(criteria.AdjustedRSquared));
        foreach (var name in new[] { "[R][S][O][A]", "[RO][SO][OA]", "[RS][RO][SO][A]" })
        {
            var other = ModelCriteria.From(Fit(name, kind), smallest, saturated, DispersionEstimator.Pearson);
            Near(other.AicFromSaturated, other.Aic - criteria.Aic);
            Assert.True(double.IsNaN(other.Dispersion) && double.IsNaN(other.Cp));
        }

        // A loose tolerance can leave a saturated model some deviance, but still no degrees of freedom.
        var options = new LogLinearOptions { Counts = new CountFitOptions { Tolerance = 0.1 } };
        var loose = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(saturated.Spec, options, TestContext.Current.CancellationToken)).Fit;
        Assert.InRange(loose.Deviance, 1e-12, 1);
        foreach (var estimator in Enum.GetValues<DispersionEstimator>())
            Assert.True(double.IsNaN(ModelCriteria.From(smallest, smallest, loose, estimator).Dispersion));
    }

    [Fact]
    public void AModelThatFitsExactlyLeavesTheRatiosUndefined()
    {
        // Each count is the product of a row number and a column number, so independence gives the table exactly.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [6, 10, 14, 9, 15, 21]);
        var exact = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b)]);
        var saturated = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b)]);
        var criteria = ModelCriteria.From(saturated, exact);
        Assert.True(double.IsNaN(criteria.RSquared) && double.IsNaN(criteria.AdjustedRSquared));
        Near(-4, ModelCriteria.From(exact, exact).AicFromSaturated);

        var constant = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, []);
        foreach (var estimator in Enum.GetValues<DispersionEstimator>())
        {
            criteria = ModelCriteria.From(constant, constant, exact, estimator);
            Assert.True(double.IsNaN(criteria.Dispersion) && double.IsNaN(criteria.Cp));
            Assert.Equal((0, 0), (criteria.RSquared, criteria.AdjustedRSquared));
        }

        Near(1, ModelCriteria.From(exact, constant).RSquared);
    }

    [Fact]
    public void C37TheCriterionOfAGroupedLogisticRegressionDiffersByAConstant()
    {
        // With the totals of A and B fixed and two severities, the table is four binomial counts. The binomial and the
        // product-multinomial likelihoods are equal.
        var (table, a, b, c) = Injuries();
        double Binomial(Func<int, double> probability)
        {
            var sum = 0.0;
            for (var i = 0; i < 4; i++)
            {
                var (other, severe) = ((int)table.Counts[2 * i], (int)table.Counts[(2 * i) + 1]);
                sum += new Distributions.BinomialDistribution(other + severe, probability(i)).LogProbability(severe);
            }

            return sum;
        }

        var smallest = TableComparisonTests.Fit(table, SamplingPlan.FixedBy(a, b), [Generator.Of(c)]);
        var fit = TableComparisonTests.Fit(table, SamplingPlan.FixedBy(a, b), [Generator.Of(a, c)]);
        var (severeIn0, severeIn1) = ((9 + 29) / 118.0, (19 + 37) / 116.0);
        Near((-2 * Binomial(_ => 94 / 234.0)) + 2, ModelCriteria.From(smallest, smallest).Aic);
        Near((-2 * Binomial(i => i < 2 ? severeIn0 : severeIn1)) + 4, ModelCriteria.From(fit, smallest).Aic);
    }

    [Fact]
    public void RestrictedFitsHaveCriteriaToo()
    {
        // An odds ratio of 1 is independence, so both routes give the same numbers.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [48, 27, 31, 54]);
        var full = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b)]);
        var smallest = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, []);
        var contrast = full.Basis.CreateContrast([0, 1, 2, 3], [1, -1, -1, 1]);
        var restricted = Restrict(contrast.EqualTo());
        var independent = TableComparisonTests.Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b)]);
        var (one, other) = (ModelCriteria.From(restricted, smallest, restricted, DispersionEstimator.Pearson),
            ModelCriteria.From(independent, smallest, restricted, DispersionEstimator.Pearson));
        Near(other.Aic, one.Aic);
        Near(other.AicFromSaturated, one.AicFromSaturated);
        Near(other.RSquared, one.RSquared);
        Near(other.AdjustedRSquared, one.AdjustedRSquared);
        Near(other.Cp, one.Cp);

        // A model with an odds ratio of 2 does not contain the one with equal means.
        Refuse("smallest", "The fit does not contain", () => ModelCriteria.From(Restrict(contrast.EqualTo([Math.Log(2)])), smallest));

        TableFit Restrict(LinearHypothesis hypothesis) => Assert.IsType<TableFitResult.Regular>(
            LogLinear.FitRestricted(full, hypothesis, TestContext.Current.CancellationToken)).Fit;
    }

    [Fact]
    public void FitsThatCannotBeComparedAreRefused()
    {
        var smallest = Fit("[R][S][O][A]");
        var middle = Fit("[RO][SO][OA]");
        var largest = Fit("[RSO][ROA]");
        const DispersionEstimator Estimator = DispersionEstimator.Pearson;
        Refuse("smallest", "The fit does not contain", () => ModelCriteria.From(smallest, middle));
        Refuse("smallest", "The fit does not contain", () => ModelCriteria.From(middle, Fit("[RS][O][A]")));
        Refuse("largest", "The largest model does not contain", () => ModelCriteria.From(largest, smallest, middle, Estimator));
        Refuse("largest", "The largest model does not contain", () => ModelCriteria.From(middle, smallest, Fit("[RSA][OA]"), Estimator));

        // Each part of the experiment must be the same.
        const string Different = "The two fits do not have the same ";
        Refuse("smallest", Different + "sampling plan", () => ModelCriteria.From(middle, Fit("[R][S][O][A]", SamplingKind.Poisson)));
        Refuse("largest", Different + "sampling plan",
            () => ModelCriteria.From(middle, smallest, Fit("[RSO][ROA]", SamplingKind.ProductMultinomial), Estimator));
        var changed = Counts.ToArray();
        changed[5]++;
        Refuse("smallest", Different + "counts", () => ModelCriteria.From(middle, Fit("[R][S][O][A]", counts: changed)));
        Refuse("largest", Different + "counts", () => ModelCriteria.From(middle, smallest, Fit("[RSO][ROA]", counts: changed), Estimator));

        Assert.Throws<ArgumentOutOfRangeException>("estimator", () => ModelCriteria.From(middle, smallest, largest, (DispersionEstimator)2));
        Assert.Throws<ArgumentNullException>("fit", () => ModelCriteria.From(null!, smallest));
        Assert.Throws<ArgumentNullException>("smallest", () => ModelCriteria.From(middle, null!));
        Assert.Throws<ArgumentNullException>("largest", () => ModelCriteria.From(middle, smallest, null!, Estimator));
    }

    // The name lists the generators, with one letter for each axis.
    private static TableFit Fit(string name, SamplingKind kind = SamplingKind.Multinomial, bool sum = false, long[]? counts = null)
    {
        var generators = name.Trim('[', ']').Split("][")
            .Select(part => Generator.Of([.. part.Select(letter => Axes["RSOA".IndexOf(letter, StringComparison.Ordinal)])]));
        var plan = kind switch
        {
            SamplingKind.Poisson => SamplingPlan.Poisson,
            SamplingKind.Multinomial => SamplingPlan.FixedTotal,
            _ => SamplingPlan.FixedBy(Axes[2])
        };
        return TableComparisonTests.Fit(CountTable.Create(Axes, counts ?? Counts), plan, [.. generators],
            sum ? CodingOptions.Sum : CodingOptions.Treatment);
    }

    private static void Refuse(string parameter, string message, Action action) =>
        Assert.StartsWith(message, Assert.Throws<ArgumentException>(parameter, action).Message, StringComparison.Ordinal);

    private sealed record Expected(string Name, int DegreesOfFreedom, double FromSaturated, double RSquared, double Adjusted,
        double[] Aic, double PearsonCp, double DevianceCp);
}
