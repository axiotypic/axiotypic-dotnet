// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Fills missing double values with a training mean or median and optionally scales the result.</summary>
/// <remarks>
/// Start with <see cref="Features.ImputeMean"/> or <see cref="Features.ImputeMedian"/>, then choose at most one
/// scaling rule. Fitting always works in the same order. It learns the fill value from the recorded training
/// values, fills the gaps, and learns the center and scale from all the filled training rows. New rows reuse
/// these numbers. No rule limits a new value to the range seen in training.
/// </remarks>
public sealed class NumericFeature : Feature
{
    private readonly bool _fillsWithMedian;
    private readonly NumericScaling _scaling;

    internal NumericFeature(ColumnRef<double> source, bool fillsWithMedian, NumericScaling scaling = NumericScaling.None)
        : base(source) => (_fillsWithMedian, _scaling) = (fillsWithMedian, scaling);

    /// <summary>Centers and scales the column after replacing missing values.</summary>
    /// <returns>A new branch that subtracts the filled training mean and divides by the training scale.</returns>
    /// <remarks>
    /// The scale is the population standard deviation. Square each distance from the mean, average over
    /// all filled training rows, then take the square root. For 0, 2 and NaN the filled values are 0, 2
    /// and 1, so the mean is 1 and the scale is <c>sqrt(2/3)</c>. A constant column uses scale one.
    /// New rows use the same center and scale. In this example a new 2 becomes
    /// <c>(2 − 1) / sqrt(2/3)</c>, about 1.225. It is that many training standard deviations
    /// above the mean. Filling the gap reduced the scale because the new value adds zero to
    /// the sum of squared distances while increasing the count from two to three.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This branch already has a scaling rule.</exception>
    public NumericFeature Standardize() => With(NumericScaling.Standardize);

    /// <summary>Maps the smallest filled training value to 0 and the largest to 1.</summary>
    /// <returns>A new branch that subtracts the training minimum and divides by the training range.</returns>
    /// <remarks>
    /// The range is the maximum minus the minimum. This rule is also called min-max scaling. For 1, 3, 5, 7
    /// and 9 the range is 8, so 3 becomes <c>(3 − 1) / 8 = 0.25</c>. A constant column uses scale one.
    /// A new value outside the training range gives a result below 0 or above 1. In this example 11 becomes 1.25.
    /// One extreme training value sets the range and moves all the others close together.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This branch already has a scaling rule.</exception>
    public NumericFeature ScaleByRange() => With(NumericScaling.Range);

    /// <summary>Centers the column at its median and scales it by the distance between its quartiles.</summary>
    /// <returns>A new branch that subtracts the filled training median and divides by the interquartile range.</returns>
    /// <remarks>
    /// A quarter of the values lie at or below the lower quartile and three quarters at or below the upper one. A few
    /// extreme training values hardly move the quartiles or the median, so this rule is also called robust scaling.
    /// The extreme values stay in the data, far from zero, and can still have a large effect on a fitted model.
    /// <para>
    /// Quartiles use <see cref="QuantileMethod.Linear"/>. Sort the <c>n</c> filled training values and count
    /// positions from zero. The lower quartile is at <c>(n − 1) / 4</c>, the median at <c>(n − 1) / 2</c> and the
    /// upper quartile at <c>3(n − 1) / 4</c>. Between two positions, take the same fraction of the way
    /// between their values. For 1, 3, 5, 7 and 9 the quartiles are 3 and 7, the median is 5 and the scale is 4, so
    /// 9 becomes <c>(9 − 5) / 4 = 1</c>.
    /// </para>
    /// <para>
    /// Each filled gap adds a value in the middle and can bring the quartiles closer together. With one gap filled
    /// by 5 in this example, the quartiles are 3.5 and 6.5 and the scale is 3.
    /// </para>
    /// <para>
    /// A constant column uses scale one. If the values differ but the quartiles are equal, fitting throws an
    /// exception. This happens when about half the rows or more share one value, for example after filling many gaps.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">This branch already has a scaling rule.</exception>
    public NumericFeature ScaleByInterquartileRange() => With(NumericScaling.InterquartileRange);

    private NumericFeature With(NumericScaling scaling) => _scaling != NumericScaling.None
        ? throw new InvalidOperationException($"Column '{Source.Name}' already has a scaling rule.")
        : new((ColumnRef<double>)Source, _fillsWithMedian, scaling);

    internal override FittedFeature Fit(FrameColumnIndex train, DesignMatrixBuilder builder, int[]? sourceRows)
    {
        var column = (ColumnRef<double>)Source;
        var values = Read(train, column, sourceRows, nameof(train));
        var buffer = new double[values.Length];
        var count = 0;
        foreach (var value in values)
        {
            if (!double.IsNaN(value))
            {
                buffer[count++] = value;
            }
        }

        if (count == 0)
        {
            throw new ArgumentException($"Cannot impute '{Source.Name}' without a present training value.", nameof(train));
        }

        // Use the scaler's training mean. A rounded sum of identical values can otherwise introduce variation
        // during filling, and large opposite values can hide smaller observations.
        ReadOnlySpan<double> observed = buffer.AsSpan(0, count);
        var fill = _fillsWithMedian ? observed.Median() : TrainingMean.Compute(observed).Mean;
        if (count != values.Length)
        {
            Fill(values, buffer, fill);
        }

        var fitted = _scaling switch
        {
            NumericScaling.None => new FittedNumericFeature(column, _fillsWithMedian, fill),
            NumericScaling.Standardize => new FittedNumericFeature(column, _fillsWithMedian, fill, FitStandardizer(buffer)),
            NumericScaling.Range => FitRange(buffer),
            _ => FitInterquartileRange(buffer),
        };
        fitted.ApplyScaling(buffer, sourceRows);
        builder.PreparedContinuous(Source.Name, buffer);
        return fitted;

        FittedStandardizer FitStandardizer(double[] filled)
        {
            try
            {
                return Transforms.Standardize().FitSpan(new ReadOnlyTensorSpan<double>(filled, [filled.Length, 1]));
            }
            catch (OverflowException error)
            {
                throw CannotRepresentScale(error);
            }
        }

        FittedNumericFeature FitRange(ReadOnlySpan<double> filled)
        {
            var minimum = TensorPrimitives.Min(filled);
            return WithScale(minimum, TensorPrimitives.Max(filled) - minimum);
        }

        FittedNumericFeature FitInterquartileRange(ReadOnlySpan<double> filled)
        {
            // This distance is measured between neighbors, so it keeps digits that two rounded quartiles can lose.
            var range = SampleShape.InterquartileRange(filled);
            return range == 0 && filled.ContainsAnyExcept(filled[0])
                ? throw new ArgumentException($"Cannot scale '{Source.Name}' by its interquartile range. The training values " +
                    "differ after filling, but their quartiles are equal. Choose another scaling rule.", nameof(train))
                : WithScale(filled.Median(), range);
        }

        FittedNumericFeature WithScale(double center, double scale) => double.IsFinite(scale)
            ? new FittedNumericFeature(column, _fillsWithMedian, fill, _scaling, center, scale == 0 ? 1 : scale)
            : throw CannotRepresentScale(null);

        OverflowException CannotRepresentScale(Exception? error) =>
            new($"Cannot represent the training scale for '{column.Name}'.", error);
    }

    internal static ReadOnlySpan<double> Read(FrameColumnIndex frame, ColumnRef<double> column, int[]? sourceRows,
        string parameterName)
    {
        var series = frame.Typed(column, parameterName);
        if (series.IsCategorical)
        {
            throw new ArgumentException($"Cannot impute category codes in '{column.Name}'.", parameterName);
        }

        var values = FrameSeries<double>.Values(series, parameterName);
        for (var row = 0; row < values.Length; row++)
        {
            if (double.IsInfinity(values[row]))
            {
                throw new ArgumentException($"Infinite value in '{column.Name}' at row {sourceRows?[row] ?? row}.", parameterName);
            }
        }

        return values;
    }

    internal static void Fill(ReadOnlySpan<double> values, Span<double> buffer, double fill)
    {
        for (var row = 0; row < values.Length; row++)
        {
            buffer[row] = double.IsNaN(values[row]) ? fill : values[row];
        }
    }
}
