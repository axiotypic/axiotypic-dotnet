// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class NumericScalingTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<double> Score = Col.Named<double>("score");
    private static readonly double[] Worked = [1, 3, 5, 7, 9];

    public static TheoryData<bool, NumericScaling> Rules
    {
        get
        {
            var rules = new TheoryData<bool, NumericScaling>();
            foreach (var scaling in Enum.GetValues<NumericScaling>())
            {
                rules.Add(false, scaling);
                rules.Add(true, scaling);
            }

            return rules;
        }
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Durations(params double[] values) => [ReadOnlySeries.Create(values, "hours")];

    private static FittedNumericFeature Fitted(NumericFeature branch, params double[] train) =>
        Assert.IsType<FittedNumericFeature>(Assert.Single(Features.Combine(branch).Fit(Durations(train)).Features));

    private static double[] Transform(NumericFeature branch, double[] train, params double[] query) =>
        Values(Features.Combine(branch).Fit(Durations(train)).Transform(Durations(query)));

    private static double[] Values(DesignMatrix matrix) =>
        [.. Enumerable.Range(0, matrix.RowCount).Select(row => matrix[row, 0])];

    private static NumericFeature Scaled(NumericFeature branch, NumericScaling scaling) => scaling switch
    {
        NumericScaling.Standardize => branch.Standardize(),
        NumericScaling.Range => branch.ScaleByRange(),
        NumericScaling.InterquartileRange => branch.ScaleByInterquartileRange(),
        _ => branch,
    };

    [Fact]
    public void AMedianFillsAGapInTheOriginalUnits()
    {
        var feature = Fitted(Hours.ImputeMedian(), Worked);
        Assert.Equal((5, NumericScaling.None, 0, 1), (feature.FillValue, feature.Scaling, feature.Center, feature.Scale));
        Assert.Null(feature.Standardizer);
        Assert.Equal([5d, 2, 900], Transform(Hours.ImputeMedian(), Worked, double.NaN, 2, 900));

        // With an even count the median is halfway between 2 and 10. The order of the rows has no effect.
        Assert.Equal(6, Fitted(Hours.ImputeMedian(), 10, double.NaN, 1, 90, 2).FillValue);
    }

    [Fact]
    public void ARangeMapsTheTrainingExtremesToZeroAndOne()
    {
        var branch = Hours.ImputeMedian().ScaleByRange();
        var feature = Fitted(branch, Worked);
        Assert.Equal((5, NumericScaling.Range, 1, 8), (feature.FillValue, feature.Scaling, feature.Center, feature.Scale));
        Assert.Null(feature.Standardizer);
        Assert.Equal([0, 0.25, 0.5, 0.75, 1], Transform(branch, Worked, Worked));

        // New values can lie outside the range from 0 to 1.
        Assert.Equal([0.5, 1.25, -0.25], Transform(branch, Worked, double.NaN, 11, -1));
    }

    [Fact]
    public void QuartilesInterpolateBetweenPositionsCountedFromZero()
    {
        // Five values put the quartiles at positions 1 and 3, which hold 3 and 7.
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        var feature = Fitted(branch, Worked);
        Assert.Equal((5, NumericScaling.InterquartileRange, 5, 4),
            (feature.FillValue, feature.Scaling, feature.Center, feature.Scale));
        Assert.Null(feature.Standardizer);
        Assert.Equal([-1, -0.5, 0, 0.5, 1], Transform(branch, Worked, Worked));
        Assert.Equal([0, 1.5, 21.25], Transform(branch, Worked, double.NaN, 11, 90));
        ReadOnlySpan<double> sample = Worked;
        Assert.Equal((3, 7), (sample.Quantile(0.25), sample.Quantile(0.75)));

        // Four values put them at 0.75 and 2.25, which gives 0.75 and 2 + 8 / 4 = 4. Other rules give other distances.
        feature = Fitted(branch, 10, 0, 2, 1);
        Assert.Equal((1.5, 3.25), (feature.Center, feature.Scale));
        Assert.NotEqual(3.25, SampleShape.InterquartileRange<double>([0, 1, 2, 10], QuantileMethod.Weibull));
    }

    [Fact]
    public void ScalesUseTheFilledRows()
    {
        // The sorted filled values are 1, 3, 5, 5, 7 and 9. The quartiles are 3.5 and 6.5.
        double[] train = [1, 3, double.NaN, 5, 7, 9];
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        Assert.Equal((5, 5, 3), Numbers(Fitted(branch, train)));
        Assert.Equal([0, 4d / 3], Transform(branch, train, double.NaN, 9));
        Assert.Equal((5, 1, 8), Numbers(Fitted(Hours.ImputeMedian().ScaleByRange(), train)));

        // A mean of 1 gives 0, 0, 1 and 3, with median 0.5 and quartiles 0 and 1.5. The gap then differs from the center.
        train = [0, 0, 3, double.NaN];
        branch = Hours.ImputeMean().ScaleByInterquartileRange();
        Assert.Equal((1, 0.5, 1.5), Numbers(Fitted(branch, train)));
        Assert.Equal([1d / 3], Transform(branch, train, double.NaN));
        Assert.Equal((1, 0, 3), Numbers(Fitted(Hours.ImputeMean().ScaleByRange(), train)));

        // Filling with the mean can move the quartiles apart. The values 0, 0, 0, 0, 20 and 100 have quartiles 0 and 15.
        Assert.Equal((20, 0, 15), Numbers(Fitted(branch, 0, 0, 0, 0, 100, double.NaN)));

        // A median of 0 gives 0, 0, 0 and 3, with mean 0.75 and variance (3 × 0.75² + 2.25²) / 4.
        var standardized = Fitted(Hours.ImputeMedian().Standardize(), train);
        Assert.Equal((0, 0.75), (standardized.FillValue, standardized.Center));
        Assert.Equal(Math.Sqrt(1.6875), standardized.Scale, 1e-12);
        Assert.Equal(NumericScaling.Standardize, standardized.Scaling);
        Assert.NotNull(standardized.Standardizer);
        Assert.Equal((standardized.Center, standardized.Scale),
            (standardized.Standardizer.Means[0], standardized.Standardizer.Scales[0]));

        static (double, double, double) Numbers(FittedNumericFeature feature) =>
            (feature.FillValue, feature.Center, feature.Scale);
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void AConstantColumnIsMeasuredFromItsValue(bool median, NumericScaling scaling)
    {
        var branch = Scaled(median ? Hours.ImputeMedian() : Hours.ImputeMean(), scaling);
        foreach (var train in new double[][] { [3], [3, 3], [3, double.NaN, 3, double.NaN, double.NaN] })
        {
            // Without scaling the values keep their units.
            var center = scaling == NumericScaling.None ? 0 : 3;
            var feature = Fitted(branch, train);
            Assert.Equal((3, center, 1), (feature.FillValue, feature.Center, feature.Scale));
            Assert.Equal([3d - center, 5 - center, -1 - center], Transform(branch, train, double.NaN, 5, -1));
        }

        // Three copies of 0.1 can sum to a little more than 0.3. The scale must still be 1.
        Assert.Equal((0.1, 1), (Fitted(branch, 0.1, double.NaN, 0.1, 0.1).FillValue, Fitted(branch, 0.1, 0.1, 0.1).Scale));
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void AnEntirelyMissingTrainingColumnFails(bool median, NumericScaling scaling)
    {
        var plan = Features.Combine(Scaled(median ? Hours.ImputeMedian() : Hours.ImputeMean(), scaling));
        var error = Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(double.NaN, double.NaN)));
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
        var infinite = Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(1, double.PositiveInfinity)));
        Assert.Contains("row 1", infinite.Message, StringComparison.Ordinal);
        var encoder = plan.Fit(Durations(1, 2));
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(Durations(double.NegativeInfinity)));
        ReadOnlyDataFrame codes = [ReadOnlySeries.Create([1d], "hours", categories: [1d, 2])];
        Assert.Throws<ArgumentException>("train", () => plan.Fit(codes));
        Assert.Throws<ArgumentException>("data", () => encoder.Transform(codes));
    }

    [Theory]
    [InlineData(0d, 0d, 0d, 0d, 100d)] // Most visits lasted no time.
    [InlineData(1d, 9d, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN)] // Five copies of 5 fill the middle.
    public void EqualQuartilesOfAVaryingColumnFail(params double[] hours)
    {
        var plan = Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange());
        var error = Assert.Throws<ArgumentException>("train", () => plan.Fit(Durations(hours)));
        Assert.Contains("'hours'", error.Message, StringComparison.Ordinal);
        Assert.Contains("quartiles are equal", error.Message, StringComparison.Ordinal);

        // The other rules can still use the same rows.
        Assert.True(Fitted(Hours.ImputeMedian().ScaleByRange(), hours).Scale > 1);
        Assert.True(Fitted(Hours.ImputeMedian().Standardize(), hours).Scale > 1);
    }

    [Fact]
    public void ABranchTakesOneScalingRule()
    {
        NumericScaling[] rules = [NumericScaling.Standardize, NumericScaling.Range, NumericScaling.InterquartileRange];
        foreach (var first in rules)
        {
            var branch = Scaled(Hours.ImputeMedian(), first);
            foreach (var second in rules)
            {
                var error = Assert.Throws<InvalidOperationException>(() => Scaled(branch, second));
                Assert.Contains("hours", error.Message, StringComparison.Ordinal);
            }
        }

        // Each call returns a new branch, so the original can start several plans.
        var filled = Hours.ImputeMedian();
        _ = filled.ScaleByRange();
        Assert.Equal(NumericScaling.None, Fitted(filled, Worked).Scaling);
        Assert.Throws<ArgumentNullException>("column", () => Features.ImputeMedian(null!));
    }

    [Fact]
    public void ScalesNearTheLimitsOfDoublePrecisionStayFiniteOrFail()
    {
        const double max = double.MaxValue;
        Assert.Equal(0.875 * max, Fitted(Hours.ImputeMedian(), max, 0.75 * max).FillValue);

        // The new value is 2 × MaxValue above the center, which only the scaled result can represent.
        Assert.Equal([2, 1, 0], Transform(Hours.ImputeMedian().ScaleByRange(), [-max, 0], max, 0, -max));
        Assert.Equal([1.5], Transform(Hours.ImputeMedian().ScaleByInterquartileRange(), [-max, -max, 0, 0], max));
        Assert.Equal([0, 1], Transform(Hours.ImputeMedian().ScaleByRange(), [0, double.Epsilon], 0, double.Epsilon));

        foreach (var branch in new[] { Hours.ImputeMedian().ScaleByRange(), Hours.ImputeMedian().ScaleByInterquartileRange() })
        {
            var error = Assert.Throws<OverflowException>(() => Fitted(branch, -max, -max, max, max));
            Assert.Contains("hours", error.Message, StringComparison.Ordinal);

            var encoder = Features.Combine(branch).Fit(Durations(0, 0, 1e-200, 1e-200));
            double[] output = [7, 7];
            var failure = Assert.Throws<OverflowException>(() =>
                encoder.TransformInto(Durations(0, max), new TensorSpan<double>(output, [2, 1])));
            Assert.Contains("'hours' at row 1", failure.Message, StringComparison.Ordinal);
            Assert.Equal([7d, 7], output);
        }
    }

    [Fact]
    public void AMedianBetweenNeighboringDoublesKeepsThePartThatRoundingLoses()
    {
        // The doubles near 2^53 are 2 apart, so the median of these two rounds down to the first.
        var start = Math.ScaleB(1, 53);
        foreach (var sign in new[] { 1, -1 })
        {
            double[] train = [sign * start, sign * (start + 2)];
            var feature = Fitted(Hours.ImputeMedian().ScaleByInterquartileRange(), train);
            Assert.Equal((sign * start, 1), (feature.Center, feature.Scale));
            Assert.Equal([-sign, sign], Transform(Hours.ImputeMedian().ScaleByInterquartileRange(), train, train));
        }

        // The rule must not depend on where the column starts.
        double[] shifted = [start, start + 2, start + 6, start + 14];
        double[] near = [0, 2, 6, 14];
        Assert.Equal(Transform(Hours.ImputeMedian().ScaleByInterquartileRange(), near, near),
            Transform(Hours.ImputeMedian().ScaleByInterquartileRange(), shifted, shifted));
    }

    [Fact]
    public void ScalingAnExtremeQueryLeavesRoomToSubtractTheMedian()
    {
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        foreach (var max in new[] { double.MaxValue, -double.MaxValue })
        {
            var scaled = Transform(branch, [double.Epsilon, max], -max);
            Assert.Equal(-3 * Math.Sign(max), Assert.Single(scaled), 1e-15);
        }
    }

    [Fact]
    public void ScalingAnExtremeTrainingRowLeavesRoomToSubtractTheMedian()
    {
        const double max = double.MaxValue;
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        // The median is about max / 16 and the interquartile range is about 3 * max / 8.
        var scaled = Transform(branch, [-max, double.Epsilon, max / 8, max / 8], -max);
        Assert.Equal(-17.0 / 6, Assert.Single(scaled), 1e-15);
    }

    [Fact]
    public void ATinyMedianKeepsItsPrecisionWhenTheInterquartileRangeIsNormal()
    {
        const double unit = double.Epsilon;
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        foreach (var sign in new[] { 1, -1 })
        {
            // Halving the middle values separately would give 0 + 2 units instead of 3.
            double[] train = [0, sign * unit, sign * 5 * unit, sign * 4d];
            var feature = Fitted(branch, train);
            Assert.Equal((sign * 3 * unit, sign * 3 * unit, 1), (feature.FillValue, feature.Center, feature.Scale));
            Assert.Equal([0], Transform(branch, train, double.NaN));

            // The median lies halfway between the two middle values. Dividing by 1/4 makes both distances exact.
            train = [0, sign * unit, sign * 2 * unit, sign];
            Assert.Equal(sign * 2 * unit, Fitted(branch, train).Center);
            Assert.Equal([-sign * 2 * unit, sign * 2 * unit], Transform(branch, train, train[1], train[2]));

            // With range 3/4, each distance rounds to one unit. Doubling the large query would overflow.
            train[^1] = sign * 3;
            var large = sign * Math.ScaleB(1, 1023);
            Assert.Equal([-sign * unit, sign * unit, large / 0.75], Transform(branch, train, train[1], train[2], large));
        }

        // Here the interquartile range itself is too large to double.
        var half = double.MaxValue * 0.5;
        Assert.Equal(3 * unit, Fitted(branch, -double.MaxValue, -half, unit, 5 * unit, half, double.MaxValue).Center);
    }

    [Fact]
    public void AVerySmallInterquartileRangeKeepsItsPrecision()
    {
        // The median and the distance between the quartiles are both 1.5 times the smallest positive double.
        const double unit = double.Epsilon;
        var branch = Hours.ImputeMedian().ScaleByInterquartileRange();
        double[] train = [0, 3 * unit];
        var feature = Fitted(branch, train);
        Assert.Equal((2 * unit, 2 * unit), (feature.Center, feature.Scale));
        Assert.Equal([-1, 1], Transform(branch, train, train));

        // The exact result is 7/1.5 × 2^1022, which is too large. Dividing by the rounded scale would hide that.
        var encoder = Features.Combine(branch).Fit(Durations(train));
        Assert.Throws<OverflowException>(() => encoder.Transform(Durations(Math.ScaleB(7, -52))));
        Assert.Equal(4d / 1.5 * Math.ScaleB(1, 1022), encoder.Transform(Durations(Math.ScaleB(4, -52)))[0, 0]);

        // This distance is half the smallest double. The column has no tie, so say that the scale is too small.
        var error = Assert.Throws<OverflowException>(() => Fitted(branch, 0, unit));
        Assert.Contains("training scale for 'hours'", error.Message, StringComparison.Ordinal);

        // A distant value cannot hide a tie or a tiny distance.
        Assert.Throws<ArgumentException>("train", () => Fitted(branch, 0, 0, 0, 0, unit));
        Assert.Throws<ArgumentException>("train", () => Fitted(branch, 0, 0, 0, 0, double.MaxValue));
        error = Assert.Throws<OverflowException>(() => Fitted(branch, -1e300, 0, unit, 3 * unit, 1e300));
        Assert.Contains("'hours' at row 0", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(NumericScaling.Range, 1, 8)]
    [InlineData(NumericScaling.InterquartileRange, 5, 3)]
    public void HeldOutOutliersLeaveTheTrainingStatisticsAlone(NumericScaling scaling, double center, double scale)
    {
        double[] hours = [1, 3, double.NaN, 5, 7, 9];
        double[] scores = [2, 3, 5, 4, 6, 9];
        var plan = Features.Combine(Scaled(Hours.ImputeMedian(), scaling)).Then(Regressors.Ridge(1));

        // Fit the same regression to a column prepared by hand.
        var prepared = Array.ConvertAll(hours, value => ((double.IsNaN(value) ? 5 : value) - center) / scale);
        var manual = Regressors.Ridge(1).Fit(Tensor.Create(prepared, [prepared.Length, 1]), scores,
            cancellationToken: Token);
        foreach (var outlier in new[] { 1e6, -1e6 })
        {
            ReadOnlyDataFrame data =
            [
                ReadOnlySeries.Create([.. hours, outlier, double.NaN], "hours"),
                ReadOnlySeries.Create([.. scores, outlier, 1], "score"),
            ];
            var split = Splits.FromAssignments([-1, -1, -1, -1, -1, -1, 0, 0]);
            var report = FrameValidation.CrossValidateWithModels(plan, data, Score, split, Metrics.RootMeanSquaredError,
                cancellationToken: Token);
            var model = Assert.Single(report.FoldModels);
            var feature = Assert.IsType<FittedNumericFeature>(Assert.Single(model.Encoder.Features));
            Assert.Equal((5, scaling, center, scale), (feature.FillValue, feature.Scaling, feature.Center, feature.Scale));
            Assert.Equal(manual.Intercept, model.Model.Intercept);
            Assert.Equal(manual.Slopes[0], model.Model.Slopes[0]);

            double[] query = [(outlier - center) / scale, (5 - center) / scale];
            Assert.Equal(query, Values(model.Encoder.Transform(data.SliceRows(6, 2))));
            Assert.Equal(manual.Predict(Tensor.Create(query, [2, 1])), report.Predictions.Skip(6));
        }
    }

    [Fact]
    public void AFitStopsBeforePreparingAColumnAfterCancellation()
    {
        ReadOnlyDataFrame data = [ReadOnlySeries.Create(Worked, "hours"), ReadOnlySeries.Create(Worked, "score")];
        var plan = Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange()).Then(Regressors.Ridge(1));
        var canceled = new CancellationToken(true);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => plan.Fit(data, Score, cancellationToken: canceled));
        Assert.Equal(canceled, error.CancellationToken);
    }
}
