// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
}
