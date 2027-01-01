// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Regression;

public sealed class RobustErrorTests
{
    // R's own check allows a difference of 5e-12. A relative limit as well keeps the small p-values meaningful.
    private const double Tolerance = 5e-11;
    private const double RelativeTolerance = 1e-9;

    private static readonly string[] s_cases = ["gaussian", "gaussianNoInterceptOffset", "binomial", "poisson"];
    private static readonly string[] s_methods = ["HC0", "HC1", "HC2", "HC3", "groups"];

    private static readonly string[] s_numbers =
        ["estimate", "standardError", "statistic", "degreesOfFreedom", "pValue", "lower", "upper"];

    public static TheoryData<string, string> CasesAndMethods()
    {
        var data = new TheoryData<string, string>();
        foreach (var name in s_cases)
        {
            foreach (var method in s_methods)
            {
                data.Add(name, method);
            }
        }

        return data;
    }

    [Fact]
    public void TheReferenceFileHasExactlyTheCasesThatTheTestsRead() =>
        Assert.Equal(s_cases, ModelReference.RobustNames());

    [Theory]
    [MemberData(nameof(CasesAndMethods))]
    public void ErrorsTestsAndIntervalsAgreeWithSandwich(string name, string method)
    {
        var reference = ModelReference.Robust(name);
        var fit = FitCase(name, reference);
        reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), Tolerance);
        var errors = fit.WithErrors(method == "groups"
            ? ErrorMethod.Groups(GroupSeries(reference.Vector("data.group")))
            : ErrorMethod.UnequalVariance(Enum.Parse<LeverageCorrection>(method)));

        reference.CheckMatrix($"{method}.covariance", errors.Covariance, Tolerance);
        var standardErrors = reference.Vector($"{method}.standardErrors");
        var pValues = reference.Vector($"{method}.pValues");
        var quantile = reference.Number($"{method}.quantile");
        for (var i = 0; i < fit.Rank; i++)
        {
            var test = errors.GetCoefficientTest(i);
            Assert.Equal(fit.Coefficients[i], test.Estimate);
            CheckRelative(standardErrors[i], test.StandardError);
            CheckRelative(pValues[i], test.PValue);
            var (lower, upper) = test.GetConfidenceInterval();
            CheckRelative(2 * quantile * standardErrors[i], upper - lower);
            Assert.Equal(errors.Method.Name, test.Method);
        }

        var both = Contrast.Stack(Contrast.ForTerm(fit.Schema.Term("x")), Contrast.ForTerm(fit.Schema.Term("z")));
        var joint = errors.WaldTest(both.EqualTo());
        CheckRelative(reference.Number($"{method}.joint.statistic"), joint.Statistic);
        CheckRelative(reference.Number($"{method}.joint.pValue"), joint.PValue);
        Assert.Equal((2, errors.DegreesOfFreedom, 1.0, errors.Method.Name),
            (joint.NumeratorDegreesOfFreedom, joint.DenominatorDegreesOfFreedom, joint.Scaling, joint.Method));

        int? degrees = method == "groups" ? 5 : fit is GaussianFit ? fit.DegreesOfFreedom : null;
        Assert.Equal(degrees, errors.DegreesOfFreedom);
        Assert.Equal(method == "groups" ? "Groups" : method, errors.Method.Name);
    }

    [Fact]
    public void AMeanHasTheErrorsOfAHandCalculation()
    {
        // The mean is 3 and the residuals are -2, -1 and 3. Each leverage is 1/3.
        var fit = FitGaussian([1, 2, 6], builder => builder);
        Assert.Equal(14.0 / 9, Variance(LeverageCorrection.HC0), 14);
        Assert.Equal(7.0 / 3, Variance(LeverageCorrection.HC1), 14);
        Assert.Equal(7.0 / 3, Variance(LeverageCorrection.HC2), 14);
        Assert.Equal(3.5, Variance(LeverageCorrection.HC3), 14);

        // The sums of the two groups are -3 and 3, so the variance is 18/9 times 2/1 times 2/2.
        var groups = fit.WithErrors(ErrorMethod.Groups(Series.Create(["a", "a", "b"])));
        Assert.Equal(4, groups.Covariance[0, 0], 14);
        Assert.Equal(1, groups.DegreesOfFreedom);

        double Variance(LeverageCorrection correction) =>
            fit.WithErrors(ErrorMethod.UnequalVariance(correction)).Covariance[0, 0];
    }

    [Fact]
    public void TheDefaultForUnequalVarianceIsHC3() => Assert.Equal("HC3", ErrorMethod.UnequalVariance().Name);

    [Fact]
    public void AnUnknownCorrectionIsRefused() =>
        Assert.Throws<ArgumentOutOfRangeException>("correction", () => ErrorMethod.UnequalVariance((LeverageCorrection)4));

    [Theory]
    [InlineData(LeverageCorrection.HC2)]
    [InlineData(LeverageCorrection.HC3)]
    public void ARowWithALeverageOfOneIsNamed(LeverageCorrection correction)
    {
        // Only row 2 has the last predictor, so the fit passes through it.
        var fit = FitGaussian([1, 3, 9, 4, 6], builder => builder
            .Continuous("x", [0d, 1, 2, 3, 4]).Continuous("only", [0d, 0, 1, 0, 0]));
        var error = Assert.Throws<InvalidOperationException>(() => fit.WithErrors(ErrorMethod.UnequalVariance(correction)));
        Assert.StartsWith($"{correction} cannot estimate the error at row 2", error.Message, StringComparison.Ordinal);
        var slope = fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC1)).GetCoefficientTest(1);
        Assert.True(double.IsFinite(slope.StandardError) && slope.StandardError > 0);
    }

    [Theory]
    [InlineData(1e6, true)]
    [InlineData(1e3, false)]
    public void ALeverageWithinRoundingOfOneIsRefused(double distance, bool refused)
    {
        // One row lies far from the others, so its leverage is close to 1 and not equal to it.
        var fit = FitGaussian([1, 3, 2, 5, 9], builder => builder.Continuous("x", [0d, 1, 2, 3, distance]));
        if (refused)
        {
            var error = Assert.Throws<InvalidOperationException>(() => fit.WithErrors(ErrorMethod.UnequalVariance()));
            Assert.Contains("at row 4", error.Message, StringComparison.Ordinal);
            Assert.Contains("too close to 1", error.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.True(fit.WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(1).StandardError > 0);
        }
    }

    [Fact]
    public void ACoefficientThatOneRowSettlesHasNoError()
    {
        // With no intercept, nothing but its own residual of zero can give the last coefficient an error.
        var design = new DesignMatrixBuilder().Continuous("x", [1d, 2, 3, 0]).Continuous("only", [0d, 0, 0, 1]).Build();
        var fit = GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian([1d, 3, 2, 5]), Link.Identity)).GetFitOrThrow();
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0));
        Assert.True(errors.GetCoefficientTest(0).StandardError > 0.1);
        var error = Assert.Throws<InvalidOperationException>(() => errors.GetCoefficientTest(1));
        Assert.StartsWith("The HC0 error of 'only' cannot be estimated.", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => errors.ToDataFrame());
        Assert.Throws<InvalidOperationException>(
            () => errors.WaldTest(Contrast.ForTerm(fit.Schema.Term("only")).EqualTo()));
    }

    [Fact]
    public void OneTreatedGroupCannotGiveAnErrorForTheTreatment()
    {
        // The residuals of the only treated group add up to zero, so its share of the error vanishes.
        var fit = FitGaussian([1, 3, 2, 5, 4, 6, 9, 7.5], builder => builder.Continuous("treated", [0d, 0, 0, 0, 0, 0, 1, 1]));
        var errors = fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 2, 2, 3, 3, 4, 4])));

        // The difference still has the error of the untreated mean, which is far too small.
        var untreated = errors.GetCoefficientTest(0);
        var difference = errors.GetCoefficientTest(1);
        Assert.Equal(untreated.StandardError, difference.StandardError, 12);
        var treatedMean = Contrast.Linear(fit.Schema, [1, 1], "treated mean");
        Assert.Throws<InvalidOperationException>(() => errors.Estimate(treatedMean));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e7)]
    [InlineData(1e9)]
    [InlineData(1e12)]
    public void ALargeResponseDoesNotHideThatAGroupSettlesItsOwnMean(double origin)
    {
        // Each kind of row has a mean of its own, and only the last group is treated. Rounding of the large responses
        // keeps its residuals from adding up to exactly zero.
        const int Count = 40;
        var groups = new int[Count];
        var untreated = new double[Count];
        var treated = new double[Count];
        var x = new double[Count];
        var y = new double[Count];
        for (var i = 0; i < Count; i++)
        {
            var draw = i * 0.6180339887498949 % 1;
            groups[i] = i / 5;
            treated[i] = groups[i] == 7 ? 1 : 0;
            untreated[i] = 1 - treated[i];
            x[i] = untreated[i] * draw;
            y[i] = origin + 3 * draw + i * 0.7548776662466927 % 1;
        }

        var design = new DesignMatrixBuilder()
            .Continuous("untreated", untreated).Continuous("treated", treated).Continuous("x", x).Build();
        var fit = GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
        var errors = fit.WithErrors(ErrorMethod.Groups(Series.Create(groups)));
        Assert.True(errors.GetCoefficientTest(0).StandardError > 0.01);
        var error = Assert.Throws<InvalidOperationException>(() => errors.GetCoefficientTest(1));
        Assert.StartsWith("The Groups error of 'treated' cannot be estimated.", error.Message, StringComparison.Ordinal);

        // Each of these two has an error, but their difference has none.
        var both = Contrast.Stack(Contrast.Linear(fit.Schema, [1, 0, 0]), Contrast.Linear(fit.Schema, [1, 1, 0]));
        Assert.Throws<ArgumentException>("hypothesis", () => errors.WaldTest(both.EqualTo()));
    }

    [Theory]
    [InlineData(1e6)]
    [InlineData(1e11)]
    [InlineData(1e13)]
    public void RowsWithAMuchLargerVarianceDoNotHideTheErrorOfAnotherCoefficient(double scale)
    {
        // Each coefficient is the mean of three rows of its own. The residuals of the first are -1, 0 and 1, and each
        // leverage is 1/3, so the variance is 2/9 divided by the square of 2/3.
        var design = new DesignMatrixBuilder()
            .Continuous("first", [1d, 1, 1, 0, 0, 0]).Continuous("second", [0d, 0, 0, 1, 1, 1]).Build();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design,
            Response.Gaussian([1d, 2, 3, scale, 2 * scale, 3 * scale]), Link.Identity)).GetFitOrThrow();
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());

        // Rounding of the large rows can reach the small ones, at about 1e-16 of the scale.
        var tolerance = 1e-14 * scale + 1e-12;
        Assert.Equal(Math.Sqrt(0.5), errors.GetCoefficientTest(0).StandardError, tolerance);
        Assert.Equal(scale * Math.Sqrt(0.5), errors.GetCoefficientTest(1).StandardError, 1e-12 * scale);
        Assert.Equal(2, errors.ToDataFrame().Rows.Count);
        var both = Contrast.Stack(Contrast.ForTerm(fit.Schema.Term("first")), Contrast.ForTerm(fit.Schema.Term("second")));
        Assert.Equal(8, errors.WaldTest(both.EqualTo()).Statistic, 16 * tolerance);

        // The residuals of a group of its own still add up to zero.
        var groups = fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 1, 2, 2, 3])));
        Assert.Throws<InvalidOperationException>(() => groups.GetCoefficientTest(0));
        Assert.True(groups.GetCoefficientTest(1).StandardError > 0.1 * scale);
    }

    [Theory]
    [InlineData(1e-308)]
    [InlineData(1)]
    public void ATargetFarFromALargeEstimateKeepsItsPValue(double unit)
    {
        // The difference is 1.9e308, which is too large for a double. In smaller units, t is 1.9 / 0.98995 and the
        // tail of a t distribution with one degree of freedom is 1/2 - atan(t) / pi.
        var fit = FitGaussian([2e307 * unit, 1.6e308 * unit], builder => builder);
        var statistic = 1.9 / (0.7 * Math.Sqrt(2));
        var pValue = 1 - 2 * Math.Atan(statistic) / Math.PI;
        var hypothesis = Contrast.ForColumn(fit.Schema.Columns[0]).EqualTo([-1e308 * unit]);
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
        var test = errors.TTest(hypothesis);
        Assert.Equal(statistic, test.Statistic, 12);
        Assert.Equal(pValue, test.PValue, 12);
        Assert.Equal(statistic * statistic, errors.WaldTest(hypothesis).Statistic, 11);
        Assert.Equal(pValue, errors.WaldTest(hypothesis).PValue, 12);

        // The usual error is sqrt(2) times smaller than that of HC3, and has the same distribution.
        var usual = 1 - 2 * Math.Atan(statistic * Math.Sqrt(2)) / Math.PI;
        Assert.Equal(usual, fit.TTest(hypothesis).PValue, 12);
        Assert.Equal(usual, fit.WaldTest(hypothesis).PValue, 12);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(100)]
    [InlineData(48)]
    public void CountsWithAVanishingWeightKeepTheirScores(double offset)
    {
        // The scores are -1, 2 and -1, and only the last row has any information, 10 times 0.2 times 0.8.
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var binomial = GeneralizedLinearModel.FitBinomial(new RegressionSpec(design,
            Response.Binomial([0, 2, 1], [1, 2, 10]), Link.Logit, Offset.Fixed([offset, -offset, 0]))).GetFitOrThrow();
        var variance = binomial.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)).Covariance[0, 0];
        Assert.Equal(6 / (1.6 * 1.6), variance, 9);
        var groups = binomial.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 2])));
        Assert.Equal(2 * 2 / (1.6 * 1.6), groups.Covariance[0, 0], 9);

        // A Poisson count of 2 where none is expected has the score 2, and the others -1 and -1 with a mean of 2 each.
        var poisson = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design,
            Response.Poisson([2, 1, 1]), Link.Log, Offset.Fixed([-offset, 0, 0]))).GetFitOrThrow();
        variance = poisson.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)).Covariance[0, 0];
        Assert.Equal(6.0 / 16, variance, 9);
    }

    [Theory]
    [InlineData("gaussian")]
    [InlineData("poisson")]
    public void AnAliasedDesignNeedsOneOfItsColumnsLeftOut(string family)
    {
        // The three indicators add up to the intercept, so no coefficient has an estimate. Differences between groups do.
        double[] y = [1, 3, 4, 6, 8, 10, 11, 15];
        double[][] indicators = [[1, 1, 0, 0, 0, 0, 0, 0], [0, 0, 1, 1, 1, 0, 0, 0], [0, 0, 0, 0, 0, 1, 1, 1]];
        var aliased = Specify([0, 1, 2]);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.Fit(aliased, TestContext.Current.CancellationToken).Value);
        var estimable = GeneralizedLinearModel.FitEstimable(aliased).GetFitOrThrow();
        var schema = aliased.Design.Schema;
        Assert.Throws<ArgumentException>(() => estimable.Estimate(Contrast.ForColumn(schema.Columns[2])));
        var usual = estimable.Estimate(Contrast.Linear(schema, [0, -1, 1, 0]))[0];

        // The difference between the first two groups is a coefficient without the first column, and a contrast of two
        // without the last.
        var withoutFirst = Check([1, 2], [0, 1, 0]);
        var withoutLast = Check([0, 1], [0, -1, 1]);
        Assert.Equal(withoutFirst.StandardError, withoutLast.StandardError, 9);
        Assert.Equal(withoutFirst.PValue, withoutLast.PValue, 9);

        RobustTest Check(int[] kept, double[] weights)
        {
            var spec = Specify(kept);
            var fit = GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
            var difference = Contrast.Linear(spec.Design.Schema, weights);
            Assert.Equal(usual.StandardError, fit.Estimate(difference)[0].StandardError, 9);
            var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
            Assert.Equal(fit.Rank, errors.ToDataFrame().Rows.Count);

            // A contrast of the aliased design belongs to another schema, for the usual errors and for these.
            var other = Contrast.Linear(schema, [0, -1, 1, 0]);
            Assert.Throws<ArgumentException>(() => fit.Estimate(other));
            Assert.Throws<ArgumentException>(() => errors.Estimate(other));
            Assert.Throws<ArgumentException>(() => errors.TTest(other.EqualTo()));
            Assert.Throws<ArgumentException>(() => errors.WaldTest(other.EqualTo()));
            var test = errors.Estimate(difference)[0];
            Assert.Equal(usual.Estimate, test.Estimate, 9);
            return test;
        }

        RegressionSpec Specify(int[] kept)
        {
            var builder = new DesignMatrixBuilder().Intercept();
            foreach (var column in kept)
            {
                builder = builder.Continuous($"g{column}", indicators[column]);
            }

            return family == "gaussian"
                ? new RegressionSpec(builder.Build(), Response.Gaussian(y), Link.Identity)
                : new RegressionSpec(builder.Build(), Response.Poisson(Counts(y)), Link.Log);
        }
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-6)]
    [InlineData(1e-9)]
    public void ColumnsThatAreNearlyAliasedKeepTheirErrors(double distance)
    {
        // The second column is the first plus a small multiple of d. Its coefficient is that of d divided by the
        // distance, and so is its error.
        double[] x = [0, 1, 2, 3, 4, 5, 6, 7];
        double[] d = [1, -1, 0, 2, -2, 1, 0, -1];
        double[] y = [1, 3, 2, 5, 4, 8, 6, 11];
        var near = FitGaussian(y, builder => builder.Continuous("x", x)
            .Continuous("near", [.. x.Zip(d, (a, b) => a + distance * b)]));
        var apart = FitGaussian(y, builder => builder.Continuous("x", x).Continuous("d", d));
        foreach (var method in new[] { ErrorMethod.UnequalVariance(), ErrorMethod.Groups(Series.Create([1, 1, 2, 2, 3, 3, 4, 4])) })
        {
            var expected = apart.WithErrors(method);
            var actual = near.WithErrors(method);
            var tolerance = 1e-14 / distance + 1e-10;
            Assert.Equal(expected.GetCoefficientTest(2).StandardError,
                distance * actual.GetCoefficientTest(2).StandardError, tolerance);
            Assert.Equal(expected.GetCoefficientTest(2).PValue, actual.GetCoefficientTest(2).PValue, tolerance);

            // The effect of x with d held fixed is the sum of the two coefficients.
            Assert.Equal(expected.GetCoefficientTest(1).StandardError,
                actual.Estimate(Contrast.Linear(near.Schema, [0, 1, 1]))[0].StandardError, 1e-6);
            Assert.Equal(3, actual.ToDataFrame().Rows.Count);
        }
    }

    [Fact]
    public void DeclaredGroupsWithoutRowsCostNothing()
    {
        var fit = FitGaussian([1, 3, 2, 5, 4, 7], builder => builder.Continuous("x", [0d, 1, 2, 3, 4, 5]));
        var few = Measure(2);
        var many = Measure(100_000);
        Assert.Equal(few.Variance, many.Variance);
        Assert.True(many.Bytes <= few.Bytes + 256, $"{many.Bytes} bytes for many levels, and {few.Bytes} for two.");

        (double Variance, long Bytes) Measure(int levels)
        {
            int[] keys = [0, 0, 0, levels - 1, levels - 1, levels - 1];
            var index = GroupIndex.Create(Series.Create(keys, name: "g"), [.. Enumerable.Range(0, levels)]);
            var method = ErrorMethod.Groups(index);
            _ = fit.WithErrors(method);
            var start = AllocationCounter.Start();
            var errors = fit.WithErrors(method);
            return (errors.Covariance[1, 1], GC.GetAllocatedBytesForCurrentThread() - start);
        }
    }

    [Fact]
    public void CategoriesWithoutAnOrderCanBeGroups()
    {
        var fit = FitGaussian([1, 3, 2, 5, 4, 7], builder => builder.Continuous("x", [0d, 1, 2, 3, 4, 5]));
        bool[] keys = [true, true, false, false, true, false];
        var expected = fit.WithErrors(ErrorMethod.Groups(Series.Create(keys))).Covariance[1, 1];
        var flags = Series.Create(keys, categories: new CategorySet<bool>([true, false]));
        Assert.Equal(expected, fit.WithErrors(ErrorMethod.Groups(flags)).Covariance[1, 1], 14);

        DateTime[] days = [.. keys.Select(key => new DateTime(2024, 1, key ? 1 : 2))];
        var dates = Series.Create(days, categories: new CategorySet<DateTime>(days.Distinct()));
        Assert.Equal(expected, fit.WithErrors(ErrorMethod.Groups(dates)).Covariance[1, 1], 14);
    }

    [Fact]
    public void GroupsOfOneRowGiveHC1()
    {
        var reference = ModelReference.Robust("gaussian");
        var fit = FitCase("gaussian", reference);
        var rows = Series.Create(Enumerable.Range(0, fit.ObservationCount).ToArray());
        var single = fit.WithErrors(ErrorMethod.Groups(rows));
        reference.CheckMatrix("HC1.covariance", single.Covariance, Tolerance);

        // Twenty groups would give 19, and the residuals have only 17 degrees of freedom.
        Assert.Equal(17, single.DegreesOfFreedom);
    }

    [Fact]
    public void GroupsNeedTwoWithRowsAndOneKeyForEachRow()
    {
        var fit = FitGaussian([1, 3, 2, 5], builder => builder.Continuous("x", [0d, 1, 2, 3]));
        var error = Assert.Throws<InvalidOperationException>(
            () => fit.WithErrors(ErrorMethod.Groups(Series.Create([7, 7, 7, 7]))));
        Assert.Contains("at least two groups", error.Message, StringComparison.Ordinal);

        // A declared group with no row does not count.
        var declared = GroupIndex.Create(Series.Create([1, 1, 1, 1], name: "g"), [1, 2, 3]);
        Assert.Throws<InvalidOperationException>(() => fit.WithErrors(ErrorMethod.Groups(declared)));
        var two = GroupIndex.Create(Series.Create([1, 1, 3, 3], name: "g"), [1, 2, 3]);
        Assert.Equal(1, fit.WithErrors(ErrorMethod.Groups(two)).DegreesOfFreedom);

        Assert.Throws<ArgumentException>("method", () => fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 2]))));
        Assert.Throws<ArgumentException>(() => ErrorMethod.Groups(Series.Create(["a", null!, "b", "b"])));
    }

    [Fact]
    public void AJointTestNeedsMoreGroupsThanRestrictions()
    {
        var fit = FitGaussian([1, 3, 2, 5, 4, 7], builder => builder
            .Continuous("x", [0d, 1, 2, 3, 4, 5]).Continuous("z", [1d, 0, 0, 2, 1, 1]));
        var errors = fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 1, 2, 2, 2])));
        var both = Contrast.Stack(Contrast.ForTerm(fit.Schema.Term("x")), Contrast.ForTerm(fit.Schema.Term("z")));
        var error = Assert.Throws<ArgumentException>("hypothesis", () => errors.WaldTest(both.EqualTo()));
        Assert.StartsWith("The Groups errors can test at most 1 restrictions together, not 2.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DependentRestrictionsAreRefused()
    {
        var fit = FitCase("gaussian", ModelReference.Robust("gaussian"));
        var x = Contrast.ForTerm(fit.Schema.Term("x"));
        Assert.Throws<ArgumentException>("hypothesis",
            () => fit.WithErrors(ErrorMethod.UnequalVariance()).WaldTest(Contrast.Stack(x, x).EqualTo()));
    }

    [Fact]
    public void OneRestrictionGivesTheSquareOfItsTStatistic()
    {
        var fit = FitCase("gaussian", ModelReference.Robust("gaussian"));
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
        var hypothesis = Contrast.ForTerm(fit.Schema.Term("x")).EqualTo([2.5]);
        var test = errors.TTest(hypothesis);
        var joint = errors.WaldTest(hypothesis);
        Assert.Equal((test.Estimate - 2.5) / test.StandardError, test.Statistic);
        Assert.Equal(test.Statistic * test.Statistic, joint.Statistic, 10);
        Assert.Equal(test.PValue, joint.PValue, 12);
    }

    [Fact]
    public void ALargeOriginAndAChangeOfUnitsKeepTheErrors()
    {
        double[] x = [0, 1, 2, 3, 4, 5, 6, 7];
        double[] y = [1, 3, 2, 5, 4, 8, 6, 11];
        var expected = Slope(x, y);
        Assert.Equal(expected, Slope([.. x.Select(value => value + 1e9)], y), 1e-9 * expected);
        Assert.Equal(expected, Slope(x, [.. y.Select(value => value * 1e200)]) / 1e200, 1e-13 * expected);
        Assert.Equal(expected, Slope([.. x.Select(value => value * 1e-200)], y) * 1e-200, 1e-13 * expected);

        double Slope(double[] predictor, double[] response) => FitGaussian(response, builder => builder.Continuous("x", predictor))
            .WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(1).StandardError;
    }

    [Fact]
    public void ACountFitKeepsItsErrorsAtALargeOrigin()
    {
        double[] x = [0, 1, 2, 3, 4, 5, 6, 7];
        var expected = Slope(x);
        Assert.Equal(expected, Slope([.. x.Select(value => value + 1e6)]), 1e-8 * expected);

        double Slope(double[] predictor)
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous("x", predictor).Build();
            var spec = new RegressionSpec(design, Response.Poisson([1, 0, 3, 2, 6, 4, 9, 14]), Link.Log);
            return GeneralizedLinearModel.Fit(spec).GetFitOrThrow()
                .WithErrors(ErrorMethod.UnequalVariance()).GetCoefficientTest(1).StandardError;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    [InlineData(1e6)]
    public void RowsWithEqualWeightsKeepTheirErrors(double origin)
    {
        // Each pair of rows has a mean count of 5, so both fits have equal means and the same residuals. The weights are
        // then equal, and no axis of the weighted design is special. The errors are right only if both of their
        // factorizations choose the same axes.
        double[] y = [4, 6, 1, 9, 3, 7, 5, 5, 0, 10, 2, 8];
        var x = Array.ConvertAll([0.0, 0, 1, 1, 3, 3, 4, 4, 7, 7, 9, 9], value => value + origin);
        var z = Array.ConvertAll([5.0, 5, 2, 2, 8, 8, 1, 1, 6, 6, 3, 3], value => value + origin);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build();
        var counts = GeneralizedLinearModel.FitPoisson(
            new RegressionSpec(design, Response.Poisson(Counts(y)), Link.Log)).GetFitOrThrow().WithErrors(ErrorMethod.UnequalVariance());
        var normal = FitGaussian(y, terms => terms.Continuous("x", x).Continuous("z", z))
            .WithErrors(ErrorMethod.UnequalVariance());
        for (var i = 1; i < 3; i++)
        {
            Assert.Equal(1, 5 * counts.GetCoefficientTest(i).StandardError / normal.GetCoefficientTest(i).StandardError, 1e-9);
        }
    }

    [Fact]
    public void AMeanOfANewRowHasTheIntervalOfItsContrast()
    {
        var fit = (GaussianFit)FitCase("gaussianNoInterceptOffset", ModelReference.Robust("gaussianNoInterceptOffset"));
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d, double.NaN], name: "x"), ReadOnlySeries.Create([3d, 1], name: "z")];
        var rows = fit.Schema.Transform(frame);
        var intervals = errors.GetConfidenceIntervals(rows, Offset.Fixed([10d, 0]), 0.9);
        var (lower, upper) = errors.Estimate(Contrast.Linear(fit.Schema, [2, 3]))[0].GetConfidenceInterval(0.9);
        Assert.Equal(lower + 10, intervals[0].Lower, 12);
        Assert.Equal(upper + 10, intervals[0].Upper, 12);
        Assert.True(double.IsNaN(intervals[1].Lower));

        var counts = FitCase("poisson", ModelReference.Robust("poisson")).WithErrors(ErrorMethod.UnequalVariance());
        Assert.Throws<InvalidOperationException>(() => counts.GetConfidenceIntervals(rows));
    }

    [Theory]
    [InlineData("gaussian", 17.0)]
    [InlineData("poisson", double.PositiveInfinity)]
    public void TheTableNamesTheMethodInEveryRow(string name, double degreesOfFreedom)
    {
        var fit = FitCase(name, ModelReference.Robust(name));
        var errors = fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC2));
        var table = errors.ToDataFrame(0.9);
        Assert.Equal(["Intercept", "x", "z"], ((IReadOnlySeries<string>)table["term"]!).AsReadOnlySpan().ToArray());
        Assert.Equal(["HC2", "HC2", "HC2"], ((IReadOnlySeries<string>)table["method"]!).AsReadOnlySpan().ToArray());
        var test = errors.GetCoefficientTest(1);
        var (lower, upper) = test.GetConfidenceInterval(0.9);
        Assert.Equal([test.Estimate, test.StandardError, test.Statistic, degreesOfFreedom, test.PValue, lower, upper],
            s_numbers.Select(column => ((IReadOnlySeries<double>)table[column]!).AsReadOnlySpan()[1]));
    }

    [Fact]
    public void ALoadedFitSaysThatItNeedsItsRows()
    {
        foreach (var name in s_cases)
        {
            using var stream = new MemoryStream();
            FitCase(name, ModelReference.Robust(name)).Save(stream);
            stream.Position = 0;
            var loaded = GeneralizedLinearModel.Load<RegressionFit>(stream);
            foreach (var method in new[] { ErrorMethod.UnequalVariance(), ErrorMethod.Groups(Series.Create([1, 2])) })
            {
                var error = Assert.Throws<InvalidOperationException>(() => loaded.WithErrors(method));
                Assert.StartsWith("TrainingDataRequired.", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void AFitWithNoResidualsIsRefused()
    {
        var saturated = FitGaussian([1, 3], builder => builder.Continuous("x", [0d, 1]));
        var exact = FitGaussian([0, 0, 0], builder => builder.Continuous("x", [0d, 1, 2]));
        Assert.Throws<InvalidOperationException>(() => saturated.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)));
        Assert.Throws<InvalidOperationException>(() => exact.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)));
    }

    internal static RegressionFit FitCase(string name, ModelReference reference)
    {
        var x = reference.Vector("data.x");
        var z = reference.Vector("data.z");
        var y = reference.Vector("data.y");
        var builder = new DesignMatrixBuilder();
        if (name != "gaussianNoInterceptOffset")
        {
            builder = builder.Intercept();
        }

        var design = builder.Continuous("x", x).Continuous("z", z).Build();
        var spec = name switch
        {
            "gaussian" or "short" => new RegressionSpec(design, Response.Gaussian(y), Link.Identity),
            "gaussianNoInterceptOffset" => new RegressionSpec(design, Response.Gaussian(y), Link.Identity,
                Offset.Fixed(reference.Vector("data.offset"))),
            "binomial" => new RegressionSpec(design, Response.Binomial(Counts(y), Counts(reference.Vector("data.trials"))), Link.Logit),
            _ => new RegressionSpec(design, Response.Poisson(Counts(y)), Link.Log,
                Offset.LogExposure<double>(reference.Vector("data.exposure"))),
        };
        return GeneralizedLinearModel.Fit(spec).GetFitOrThrow();
    }

    private static int[] Counts(double[] values) => Array.ConvertAll(values, value => (int)value);

    private static Series<int> GroupSeries(double[] values) => Series.Create(Counts(values));

    private static GaussianFit FitGaussian(double[] y, Func<DesignMatrixBuilder, DesignMatrixBuilder> terms)
    {
        var design = terms(new DesignMatrixBuilder(y.Length).Intercept()).Build();
        return GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
    }

    internal static void CheckRelative(double expected, double actual) =>
        Assert.True(Math.Abs(actual - expected) <= RelativeTolerance * Math.Abs(expected), $"The reference is {expected:R}, got {actual:R}.");
}
