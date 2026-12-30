// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian mixed models with offsets so large that a double has no room for the response next to them.</summary>
/// <remarks>
/// If the model has a coefficient that can cancel the offsets, only that coefficient depends on their size. Each fit is compared
/// with the fit of the same response without offsets. One design is balanced, so the analysis of variance also gives its
/// restricted maximum likelihood estimates.
/// </remarks>
public sealed class MixedOffsetTests
{
    private static readonly double[] s_y = [1, 2, 4, 4, 6, 5, 7, 9, 3, 2, 4, 6];
    private static readonly double[] s_x = [0, 1, 2, 3, 0, 1, 2, 3, 0, 1, 2, 3];
    private static readonly string[] s_groups = ["a", "a", "a", "a", "b", "b", "b", "b", "c", "c", "c", "c"];

    public static TheoryData<double> Large => [1e8, 1e12, 1e15, 1e16, 1e18, -1e18, 1e300];

    [Theory]
    [InlineData(0)]
    [MemberData(nameof(Large))]
    public void ACommonOffsetLeavesTheExactMeans(double offset)
    {
        // Within the groups, the products of x and y sum to 16.5 and the squares of x to 15. The squares of y sum to 24.25, so
        // 24.25 - 16.5² / 15 = 6.1 is left with 8 degrees of freedom. The mean square between the groups is 52 / 3.
        const double Variance = 6.1 / 8;
        const double Kept = 1 - Variance / (52.0 / 3);
        const double Mean = 53.0 / 12;
        double[] groupMeans = [2.75, 6.75, 3.75];
        var fit = Fit(Specify(Line(), Same(offset)));
        Assert.Equal(1.1, fit.Coefficients[1], 1e-12);
        Assert.Equal(Variance, fit.Dispersion, 1e-6);
        Assert.Equal(-offset + Mean - 1.65, fit.Coefficients[0], Math.Max(1e-12, Math.Abs(offset) * 1e-15));
        for (var i = 0; i < s_y.Length; i++)
        {
            var mean = Mean + Kept * (groupMeans[i / 4] - Mean) + 1.1 * (s_x[i] - 1.5);
            Assert.Equal(mean, fit.FittedValues[i], 1e-6);
            Assert.Equal(s_y[i] - mean, fit.Residuals[i], 1e-6);
        }
    }

    [Theory]
    [MemberData(nameof(Large))]
    public void ACommonOffsetChangesOnlyTheIntercept(double offset)
    {
        foreach (var method in new[] { MixedModelMethod.RestrictedMaximumLikelihood, MixedModelMethod.MaximumLikelihood })
        {
            foreach (var factorization in new[] { MixedModelFactorization.Dense, MixedModelFactorization.Sparse })
            {
                CheckSame(Fit(Specify(Line(), null), method, factorization), Fit(Specify(Line(), Same(offset)), method, factorization));
            }
        }
    }

    [Theory]
    [InlineData(1e12)]
    [InlineData(1e16)]
    [InlineData(1e18)]
    [InlineData(-1e18)]
    public void AnyColumnCanCancelTheOffsets(double size)
    {
        // Without an intercept, one number cannot be subtracted from every row. The column of tenths leaves a part, because
        // neither 0.1 nor its coefficient is exact.
        var ones = Array.ConvertAll(s_x, _ => 1.0);
        var bare = new DesignMatrixBuilder().Continuous("one", ones).Continuous("x", s_x).Build();
        var tenths = new DesignMatrixBuilder().Continuous("tenth", Array.ConvertAll(ones, _ => 0.1)).Continuous("x", s_x).Build();
        var slopes = Array.ConvertAll(s_x, x => x * size);
        CheckSame(Fit(Specify(bare, null)), Fit(Specify(bare, Same(size))));
        CheckSame(Fit(Specify(bare, null)), Fit(Specify(bare, slopes)));
        CheckSame(Fit(Specify(tenths, null)), Fit(Specify(tenths, Same(size))));
        CheckSame(Fit(Specify(Line(), null)), Fit(Specify(Line(), slopes)));
        CheckSame(Fit(Specify(Line(), null)), Fit(Specify(Line(), Array.ConvertAll(slopes, slope => slope - 3 * size))));
    }

    [Fact]
    public void LargeGroupEffectsDoNotHideALargeOffset()
    {
        // The deviations of the groups are about 1e8 times the residuals. Without groups, the offsets look small next to the noise.
        double[] shifts = [-(1 << 27), 3 << 26, -(1 << 26)];
        double[] y = [.. s_y.Select((value, i) => value + shifts[i / 4])];
        var expected = FitWithRecord(Specify(Line(), null, y));
        var large = Specify(Line(), Same(1L << 46), y);
        var actual = FitWithRecord(large);
        CheckSame(expected.Result.GetFitOrThrow(), actual.Result.GetFitOrThrow(), 1e-6);

        // The first search shows that the offsets are large, and a second one gives the fit. The limit is for both together.
        var total = actual.Record.Iterations;
        Assert.InRange(total, expected.Record.Iterations + 1, 200);
        Assert.Equal(total, actual.Result.GetFitOrThrow().Iterations);
        Assert.Equal(total, FitWithRecord(large, total).Record.Iterations);
        foreach (var limit in new[] { total - 1, total - expected.Record.Iterations })
        {
            var stopped = FitWithRecord(large, limit);
            Assert.Equal(new NotConverged(limit), Assert.IsType<NotConverged>(stopped.Result.Value) with { ProjectedGradientNorm = null });
            Assert.Equal(limit, stopped.Record.Iterations);
        }
    }

    [Fact]
    public void AFailedSecondSearchDoesNotGiveTheFirstFit()
    {
        // The solver cannot fit groups that differ by this many residual standard deviations next to such offsets. The first search
        // finds a fit, but its residuals are the rounding of the offsets.
        double[] shifts = [-4e13, 6e13, -2e13];
        double[] y = [.. s_y.Select((value, i) => value + shifts[i / 4])];
        Assert.IsType<NotConverged>(GeneralizedLinearMixedModel.Fit(Specify(Line(), Same(2e19), y)).Value);
    }

    [Theory]
    [InlineData(1e18, 1e16, true)]
    [InlineData(1e18, 1e16, false)]
    [InlineData(1e18, 1e15, false)]
    [InlineData(1e18, 1e10, true)]
    [InlineData(-1e17, 1e14, false)]
    public void LargeResponsesDoNotHideALargeOffset(double offset, double size, bool one)
    {
        // Add the same number to a response and its offset. Only the mean of that row then changes. The residuals are up to eight
        // rounding steps of such a response, but the other rows show that they are not rounding.
        var added = Array.ConvertAll(s_x, _ => one ? 0 : size);
        added[1] = size;
        double[] y = [.. s_y.Zip(added, (value, more) => value + more)];
        double[] offsets = [.. added.Select(more => more + offset)];
        Assert.Equal(s_y.Select(value => value - offset), y.Zip(offsets, (value, other) => value - other));
        var expected = Fit(Specify(Line(), null, [.. y.Zip(added, (value, more) => value - more)]));
        var actual = Fit(Specify(Line(), offsets, y));
        Assert.Equal(expected.Coefficients[1], actual.Coefficients[1], 1e-12);
        Assert.Equal(expected.Dispersion, actual.Dispersion, 1e-12);
        Assert.Equal(Values(expected.Varying[0].Modes), Values(actual.Varying[0].Modes), (a, b) => Math.Abs(a - b) <= 1e-12);
        for (var i = 0; i < y.Length; i++)
        {
            // A mean next to a large response is rounded twice.
            Assert.Equal(expected.FittedValues[i], actual.FittedValues[i] - added[i], Math.Max(1e-12, added[i] * 2.3e-16));
        }
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-7)]
    [InlineData(1000)]
    [InlineData(1e5)]
    public void AnOrdinaryOffsetGivesTheFitOfTheDifferences(double size)
    {
        double[] offsets = [.. s_x.Select((x, i) => size * (1 + 0.25 * x) + 0.1 * (i % 3))];
        CheckDifferences(s_y, offsets);
        CheckDifferences([.. s_y.Zip(offsets, (y, offset) => y + offset)], offsets);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1e5)]
    public void AnExactResponseWithAnOrdinaryOffsetGivesTheFitOfTheDifferences(double size)
    {
        // The response less the offset is on a line, so the residuals are only the rounding of the differences.
        CheckDifferences([.. s_x.Select(x => 0.7 + 0.3 * x)], [.. s_x.Select(x => size * (1 + 0.25 * x))]);
    }

    [Fact]
    public void RoundingOfAVeryLargeOffsetIsNotNoise()
    {
        // The response is on a line within each group. The solver can refuse an exact fit, or find residuals that are only rounding.
        double[] y = [.. s_x.Select((x, i) => 1 + 2 * x + i / 4 * (i / 4))];
        foreach (var offset in new[] { 0, 1e16, -1e18 })
        {
            if (GeneralizedLinearMixedModel.Fit(Specify(Line(), Same(offset), y)).Value is MixedModelFit fit)
            {
                Assert.InRange(Math.Sqrt(fit.Dispersion), 0, 1e-12);
                Assert.Equal(y, fit.FittedValues.ToArray(), (a, b) => Math.Abs(a - b) <= 1e-12);
            }
        }
    }

    [Theory]
    [InlineData(1e100)]
    [InlineData(-1e100)]
    [InlineData(1e300)]
    public void OffsetsThatNoCoefficientCanCancelGiveNoFit(double offset)
    {
        // Two numbers for each coefficient are not enough for the digits of these offsets.
        var design = new DesignMatrixBuilder().Continuous("tenth", Array.ConvertAll(s_x, _ => 0.1)).Continuous("x", s_x).Build();
        Assert.IsType<NotConverged>(GeneralizedLinearMixedModel.Fit(Specify(design, Same(offset))).Value);
    }

    [Theory]
    [InlineData(1e18, true)]
    [InlineData(1e24, false)]
    public void PredictorsThatNearlyRepeatEachOtherLimitTheOffsets(double offset, bool fits)
    {
        // The two columns are nearly the same, so rounding moves their coefficients far, in opposite directions.
        var far = new DesignMatrixBuilder().Continuous("one", Array.ConvertAll(s_x, _ => 1.0))
            .Continuous("x", Array.ConvertAll(s_x, x => 1e12 + x)).Build();
        var result = GeneralizedLinearMixedModel.Fit(Specify(far, Same(offset)));
        if (!fits)
        {
            Assert.IsType<NotConverged>(result.Value);
            return;
        }

        var fit = result.GetFitOrThrow();
        var expected = Fit(Specify(Line(), null));
        Assert.Equal(1.1, fit.Coefficients[1], 1e-3);
        Assert.Equal(expected.FittedValues.ToArray(), fit.FittedValues.ToArray(), (a, b) => Math.Abs(a - b) <= 1e-3);
    }

    [Theory]
    [InlineData(1e6, 4)]
    [InlineData(1e12, 4)]
    [InlineData(1e18, 0)]
    public void PredictionsAreRefusedIfTheirTermsCancelEachOther(double size, int answers)
    {
        // At x = 3 the offset is zero, but the two terms are large and cancel.
        var fit = Fit(Specify(Line(), Array.ConvertAll(s_x, x => (x - 3) * size)));
        var alone = Fit(Specify(Line(), null));
        var expected = alone.PredictPopulationMean(alone.Specification.Design);
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        foreach (var source in new[] { fit, GeneralizedLinearMixedModel.Load(stream) })
        {
            for (var i = 0; i < 4; i++)
            {
                ReadOnlyDataFrame row = [ReadOnlySeries.Create([s_x[i]], name: "x")];
                var offset = Offset.Fixed([(s_x[i] - 3) * size]);
                double[]? mean = null;
                var error = Record.Exception(() => mean = source.PredictPopulationMean(source.Schema.Transform(row), offset));
                Assert.Equal(i < answers, mean is not null);
                if (mean is null)
                {
                    Assert.IsType<InvalidOperationException>(error);
                    continue;
                }

                Assert.Equal(expected[i], mean[0], 0.01 * Math.Sqrt(fit.Dispersion));
            }
        }
    }

    [Fact]
    public void AMissingValueIsNotRefused()
    {
        // The random slope has a predictor of its own. A row without it has no mean, so it has no digits to lose.
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(s_y, name: "y"), ReadOnlySeries.Create(s_x, name: "x"),
            ReadOnlySeries.Create(Array.ConvertAll(s_x, x => 1 + x), name: "z"),
            ReadOnlySeries.Create(s_groups, name: "g", categories: ReadOnlyCategorySet.Create<string>(["a", "b", "c"])),
            ReadOnlySeries.Create(Same(1e16), name: "offset"),
        ];
        var fit = Fit(Formula.Gaussian("y").On(
            Formula.Intercept + Formula.Continuous<double>("x") +
                Formula.Varying(Formula.Continuous<double>("z"), Formula.Group<string>("g")),
            offset: Formula.FixedOffset<double>("offset")).Bind(frame));
        var predictor = fit.ToPredictor();
        foreach (var predict in new Func<ReadOnlyDataFrame, double[]>[] { Predict, predictor.Predict })
        {
            var means = predict(Rows(double.NaN, 0));
            Assert.Equal(double.NaN, means[0]);
            Assert.Equal(-1e16, means[1], 1e3);
            Assert.StartsWith("The terms of row 0 ", Assert.Throws<InvalidOperationException>(() => predict(Rows(2, 0))).Message,
                StringComparison.Ordinal);
            Assert.StartsWith("The terms of row 1 ", Assert.Throws<InvalidOperationException>(() => predict(Rows(double.NaN, 1e16))).Message,
                StringComparison.Ordinal);
        }

        static ReadOnlyDataFrame Rows(double first, double second) =>
        [
            ReadOnlySeries.Create([1.0, 1], name: "x"), ReadOnlySeries.Create([first, 2], name: "z"),
            ReadOnlySeries.Create(["b", "b"], name: "g"), ReadOnlySeries.Create([1e16, second], name: "offset"),
        ];

        double[] Predict(ReadOnlyDataFrame rows)
        {
            var effects = fit.Varying[0];
            var groups = ((GroupIndex<string>)effects.Groups).Map(rows.Column<string>("g").AsReadOnlySpan());
            return fit.PredictMean(fit.Schema.Transform(rows), [effects.ForRows(effects.Schema.Transform(rows), groups)],
                Offset.Fixed(rows.Column<double>("offset")));
        }
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(1e12, true)]
    [InlineData(1e16, false)]
    [InlineData(-1e18, false)]
    public void PredictionsAreRefusedIfTheirCoefficientsLackTheDigits(double offset, bool predicts)
    {
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(s_y, name: "y"), ReadOnlySeries.Create(s_x, name: "x"),
            ReadOnlySeries.Create(s_groups, name: "g", categories: ReadOnlyCategorySet.Create<string>(["a", "b", "c"])),
            ReadOnlySeries.Create(Same(offset), name: "offset"),
        ];
        var x = Formula.Continuous<double>("x");
        var fit = Fit(Formula.Gaussian("y").On(Formula.Intercept + x + Formula.Varying(Formula.Intercept, Formula.Group<string>("g")),
            offset: Formula.FixedOffset<double>("offset")).Bind(frame));
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        var loaded = GeneralizedLinearMixedModel.Load(stream);
        var predictor = fit.ToPredictor();
        using var small = new MemoryStream();
        predictor.Save(small);
        small.Position = 0;
        Func<ReadOnlyDataFrame, double[]>[] predictions =
        [
            rows => Predict(fit, rows), rows => Predict(loaded, rows), predictor.Predict, RegressionPredictor.Load(small).Predict,
        ];

        // Without its offset, a mean is about as large as the intercept, and one number has the digits that it needs.
        var other = Rows(0);
        var expected = predictions[0](other);
        Assert.All(predictions, predict => Assert.Equal(expected, predict(other)));

        var same = Rows(offset);
        if (predicts)
        {
            expected = predictions[0](same);
            Assert.All(predictions, predict => Assert.Equal(expected, predict(same)));
            Assert.Equal(fit.FittedValues[5], expected[1], 0.01 * Math.Sqrt(fit.Dispersion));
            Assert.Equal(1.1 / Math.Sqrt(6.1 / 8 / 15), fit.GetCoefficientTest(1).Statistic, 1e-6);
            return;
        }

        Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(1));
        foreach (var predict in predictions)
        {
            var error = Assert.Throws<InvalidOperationException>(() => predict(same));
            Assert.StartsWith("The terms of row 1 ", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<InvalidOperationException>(() => fit.PredictPopulationMean(fit.Specification.Design, fit.Specification.Offset));
        double[] destination = [3, 4];
        Assert.Throws<InvalidOperationException>(() => predictor.PredictInto(same, destination));
        Assert.Equal([3, 4], destination);

        static ReadOnlyDataFrame Rows(double offset) =>
        [
            ReadOnlySeries.Create([2.0, 1], name: "x"), ReadOnlySeries.Create(["c", "b"], name: "g"),
            ReadOnlySeries.Create([0, offset], name: "offset"),
        ];

        static double[] Predict(MixedModelFit fit, ReadOnlyDataFrame rows)
        {
            var effects = fit.Varying[0];
            var groups = ((GroupIndex<string>)effects.Groups).Map(rows.Column<string>("g").AsReadOnlySpan());
            return fit.PredictMean(fit.Schema.Transform(rows), [effects.ForRows(effects.Schema.Transform(2), groups)],
                Offset.Fixed(rows.Column<double>("offset")));
        }
    }

    [Fact]
    public void AnExactFitPredictsWithAnOrdinaryOffset()
    {
        // The residuals are only rounding, so 0.01 of their standard deviation is less than the rounding of any coefficient.
        var fit = Fit(Specify(Line(), Same(1000), [.. s_x.Select(x => 0.7 + 0.3 * x)]));
        Assert.InRange(Math.Sqrt(fit.Dispersion), 0, 1e-12);
        Assert.Equal(1.6, fit.PredictPopulationMean(fit.Specification.Design, fit.Specification.Offset)[3], 1e-11);
    }

    // The fit of the response less the offsets, without an offset, must have the same bits.
    private static void CheckDifferences(double[] y, double[] offsets)
    {
        var expected = Fit(Specify(Line(), null, [.. y.Zip(offsets, (value, offset) => value - offset)]));
        var actual = Fit(Specify(Line(), offsets, y));
        Assert.Equal(expected.Coefficients.AsReadOnlySpan(), actual.Coefficients.AsReadOnlySpan());
        Assert.Equal(expected.Dispersion, actual.Dispersion);
        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood);
        Assert.Equal(Values(expected.Varying[0].Modes), Values(actual.Varying[0].Modes));
        Assert.Equal(Values(expected.Covariance), Values(actual.Covariance));
    }

    private static void CheckSame(MixedModelFit expected, MixedModelFit actual, double tolerance = 1e-12)
    {
        var slope = expected.Rank - 1;
        Assert.Equal(expected.FittedValues.ToArray(), actual.FittedValues.ToArray(), (a, b) => Math.Abs(a - b) <= tolerance);
        Assert.Equal(expected.Residuals.ToArray(), actual.Residuals.ToArray(), (a, b) => Math.Abs(a - b) <= tolerance);
        Assert.Equal(expected.Dispersion, actual.Dispersion, tolerance);
        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood, 100 * tolerance);
        Assert.Equal(expected.Covariance[slope, slope], actual.Covariance[slope, slope], tolerance);
        Assert.Equal(1, actual.Varying[0].Covariance[0, 0] / expected.Varying[0].Covariance[0, 0], Math.Max(tolerance, 1e-8));
        Assert.Equal(Values(expected.Varying[0].Modes), Values(actual.Varying[0].Modes), (a, b) => Math.Abs(a - b) <= tolerance);
    }

    private static MixedModelFit Fit(RegressionSpec spec, MixedModelMethod method = MixedModelMethod.Automatic,
        MixedModelFactorization factorization = MixedModelFactorization.Automatic) =>
        GeneralizedLinearMixedModel.Fit(spec, method, factorization: factorization).GetFitOrThrow();

    private static RecordedFit<MixedModelFit> FitWithRecord(RegressionSpec spec, int limit = 300) =>
        GeneralizedLinearMixedModel.Fit(spec, new MixedFitOptions { MaxIterations = limit }, TestContext.Current.CancellationToken);

    private static double[] Values(ReadOnlyTensorSpan<double> matrix)
    {
        var values = new double[(int)matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    private static DesignMatrix Line() => new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build();

    private static double[] Same(double value) => Array.ConvertAll(s_x, _ => value);

    private static RegressionSpec Specify(DesignMatrix design, double[]? offsets, double[]? y = null) =>
        new RegressionSpec(design, Response.Gaussian(y ?? s_y), Link.Identity, offsets is null ? null : Offset.Fixed(offsets))
            .WithVarying(GroupIndex.Create(Series.Create(s_groups, name: "g"), ["a", "b", "c"]),
                new DesignMatrixBuilder(s_x.Length).Intercept().Build());
}
