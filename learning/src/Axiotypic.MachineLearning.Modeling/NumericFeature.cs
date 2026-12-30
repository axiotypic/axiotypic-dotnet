// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Fills missing double values with a training mean and optionally standardizes the result.</summary>
public sealed class NumericFeature : Feature
{
    private readonly bool _standardize;

    internal NumericFeature(ColumnRef<double> source, bool standardize) : base(source) => _standardize = standardize;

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
    /// <exception cref="InvalidOperationException">This branch already requests scaling.</exception>
    public NumericFeature Standardize() => _standardize
        ? throw new InvalidOperationException($"Column '{Source.Name}' already requests standardization.")
        : new((ColumnRef<double>)Source, standardize: true);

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
        var mean = TrainingMean.Compute(buffer.AsSpan(0, count)).Mean;
        if (count != values.Length)
        {
            Fill(values, buffer, mean);
        }

        FittedStandardizer? scaler = null;
        if (_standardize)
        {
            try
            {
                scaler = Transforms.Standardize().FitSpan(new ReadOnlyTensorSpan<double>(buffer, [buffer.Length, 1]));
            }
            catch (OverflowException error)
            {
                throw new OverflowException($"Cannot represent the training scale for '{column.Name}'.", error);
            }

            scaler.TransformColumn(buffer, column.Name, sourceRows);
        }

        builder.PreparedContinuous(Source.Name, buffer);
        return new FittedNumericFeature(column, mean, scaler);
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

    internal static void Fill(ReadOnlySpan<double> values, Span<double> buffer, double mean)
    {
        for (var row = 0; row < values.Length; row++)
        {
            buffer[row] = double.IsNaN(values[row]) ? mean : values[row];
        }
    }
}
