// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class FractionalStatisticsTests
{
    [Fact]
    public void IntegersKeepTheirFractionsAcrossAllThreeInputs()
    {
        var series = Series.Wrap([1, 2]);
        var span = series.AsReadOnlySpan();
        var sequence = Enumerable.Range(1, 2);

        Assert.Equal(1.5, series.MeanAsDouble());
        Assert.Equal(0.5, series.VarianceAsDouble());
        Assert.Equal(0.25, series.PopulationVarianceAsDouble());
        Assert.Equal(1.25, series.Quantile<int, double>(0.25));
        Assert.Equal(1.5, Stats.MeanAsDouble(span));
        Assert.Equal(0.5, Stats.VarianceAsDouble(span));
        Assert.Equal(0.25, Stats.PopulationVarianceAsDouble(span));
        Assert.Equal(1.5, Sequence.MeanAsDouble(sequence));
        Assert.Equal(0.5, Sequence.VarianceAsDouble(sequence));
        Assert.Equal(0.25, Sequence.PopulationVarianceAsDouble(sequence));

        Assert.Equal(1, series.Mean());
        Assert.Equal(1, series.Variance());
        Assert.Equal(0, series.PopulationVariance());
        Assert.Equal(1.5, series.Mean<int, double>());
        Assert.Equal(0.5, series.Variance<int, double>());
        Assert.Equal(1.0, series.Variance<int, double>(series.Mean()));
    }

    [Fact]
    public void SuppliedFractionalMeanIsUsedEvenWhenItDiffersFromTheSampleMean()
    {
        var series = Series.Wrap([1, 2]).AsReadOnly();
        var span = series.AsReadOnlySpan();
        var sequence = Enumerable.Range(1, 2);

        Assert.Equal(0.5, series.VarianceAsDouble(series.MeanAsDouble()));
        // The squared deviations from 1.25 sum to 1/16 + 9/16.
        Assert.Equal(0.625, series.VarianceAsDouble(mean: 1.25));
        Assert.Equal(0.3125, series.PopulationVarianceAsDouble(1.25));
        Assert.Equal(0.625, Stats.VarianceAsDouble(span, 1.25));
        Assert.Equal(0.3125, Stats.PopulationVarianceAsDouble(span, 1.25));
        Assert.Equal(0.625, Sequence.VarianceAsDouble(sequence, 1.25));
        Assert.Equal(0.3125, Sequence.PopulationVarianceAsDouble(sequence, 1.25));
    }

    [Fact]
    public void ADoubleCenterPreservesDifferencesThatConversionWouldLose()
    {
        const long Origin = 1L << 60;
        var large = Series.Wrap([Origin, Origin + 1]);
        Assert.Equal(0.5, large.VarianceAsDouble());
        Assert.Equal(1.0, large.VarianceAsDouble(Origin));
        // The center is closer to 1 than the next representable float.
        Assert.Equal(Math.ScaleB(1.0, -60), Series.Wrap([1f]).PopulationVarianceAsDouble(1 + Math.ScaleB(1.0, -30)));
        Assert.Equal(1.0, Series.Wrap([long.MaxValue]).PopulationVarianceAsDouble(Math.ScaleB(1.0, 63)));
    }

    [Fact]
    public void MissingValuesAndShortSamplesKeepTheirExistingRules()
    {
        var missing = Series.Wrap<NaInt<int>>([1, NaInt<int>.Na]);
        Assert.True(double.IsNaN(missing.MeanAsDouble()));
        Assert.True(double.IsNaN(missing.VarianceAsDouble(1.5)));
        Assert.True(double.IsNaN(missing.PopulationVarianceAsDouble()));
        Assert.True(double.IsNaN(Series.Wrap([1, 2]).VarianceAsDouble(double.NaN)));
        Assert.Throws<EmptySequenceException>(() => Sequence.MeanAsDouble(Array.Empty<int>()));
        Assert.Throws<EmptySequenceException>(() => Stats.PopulationVarianceAsDouble<int>([], 1.5));
        Assert.Throws<NumericsArgumentException>(() => Series.Wrap([1]).VarianceAsDouble(1.5));
        Assert.Equal(0.0, Series.Wrap([1]).PopulationVarianceAsDouble());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TensorsKeepTheirFractions(int stride)
    {
        int[] values = stride == 1 ? [1, 2] : [1, int.MaxValue, 2];
        var view = values.AsReadOnlyTensorSpan([2], [stride]);

        Assert.Equal(1.5, view.MeanAsDouble());
        Assert.Equal(0.5, view.VarianceAsDouble());
        Assert.Equal(0.25, view.PopulationVarianceAsDouble());
        Assert.Equal(0.5, view.VarianceAsDouble(1.5));
        Assert.Equal(0.25, view.PopulationVarianceAsDouble(mean: 1.5));
        Assert.Equal(0.625, Stats.VarianceAsDouble(view, 1.25));
        Assert.Equal(0.3125, Stats.PopulationVarianceAsDouble(view, 1.25));

        Assert.Equal(1, view.Mean());
        Assert.Equal(1, view.Variance());
        Assert.Equal(0, view.PopulationVariance());
        Assert.Equal(1.5, view.Mean<int, double>());
        Assert.Equal(0.5, view.Variance<int, double>());
        Assert.Equal(1.0, view.Variance<int, double>(view.Mean()));
    }

    [Fact]
    public void TensorsFollowTheRulesForMissingValuesAndShape()
    {
        NaInt<int>[] missing = [1, 7, NaInt<int>.Na];
        Assert.True(double.IsNaN(missing.AsReadOnlyTensorSpan([2], [2]).MeanAsDouble()));
        Assert.True(double.IsNaN(missing.AsReadOnlyTensorSpan([2], [2]).VarianceAsDouble(1.5)));
        Assert.True(double.IsNaN(missing.AsReadOnlyTensorSpan([2], [2]).PopulationVarianceAsDouble()));
        Assert.Throws<EmptySequenceException>(() =>
            ReadOnlySeries<int>.Empty.AsReadOnlyTensorSpan().MeanAsDouble());
        Assert.Throws<EmptySequenceException>(() =>
            ReadOnlySeries<int>.Empty.AsReadOnlyTensorSpan().PopulationVarianceAsDouble(1.5));

        int[] values = [1, 2];
        Assert.Throws<NumericsArgumentException>(() => values.AsReadOnlyTensorSpan([1], [0]).VarianceAsDouble(1.5));
        Assert.Throws<NumericsArgumentException>(() => values.AsReadOnlyTensorSpan([1, 2]).MeanAsDouble());
        Assert.Throws<NumericsArgumentException>(() => values.AsReadOnlyTensorSpan([1, 2]).VarianceAsDouble());
        Assert.Throws<NumericsArgumentException>(() =>
            values.AsReadOnlyTensorSpan([1, 2]).PopulationVarianceAsDouble());
    }

    [Fact]
    public void GroupedSampleVarianceAgreesWithATensor()
    {
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 2], "id"), Series.Create([1, 10, 2, 14], "x"));
        var grouped = frame.GroupByColumns(Col.Named<int>("id"))
            .Summarize(Col.Named<int>("x").Variance()).Column<double>("x_variance");
        int[] values = [1, 10, 2, 14];

        Assert.Equal(0.5, grouped[0]);
        Assert.Equal(8.0, grouped[1]);
        Assert.Equal(grouped[0], values.AsReadOnlyTensorSpan([2], [2]).VarianceAsDouble());
        Assert.Equal(grouped[1], values.AsReadOnlyTensorSpan(1, [2], [2]).VarianceAsDouble());
    }

    [Fact]
    public void LiteralsAndNullArraysStillChooseTheSpan()
    {
        int[]? none = null;
        Assert.Equal(1.5, Stats.MeanAsDouble<int>([1, 2]));
        Assert.Equal(0.5, Stats.VarianceAsDouble<int>([1, 2]));
        Assert.Equal(0.25, Stats.PopulationVarianceAsDouble(span: new[] { 1, 2 }));
        Assert.Throws<EmptySequenceException>(() => Stats.MeanAsDouble<int>(default));
        Assert.Throws<EmptySequenceException>(() => none.MeanAsDouble());
        Assert.Throws<NumericsArgumentException>(() => none.VarianceAsDouble());
    }
}
