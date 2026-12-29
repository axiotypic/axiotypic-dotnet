// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Mean filling and optional population scaling learned on training rows.</summary>
public sealed class FittedNumericFeature : FittedFeature
{
    internal FittedNumericFeature(ColumnRef<double> source, double fillValue, FittedStandardizer? standardizer)
        : base(source) => (FillValue, Standardizer) = (fillValue, standardizer);

    /// <summary>Gets the mean of the present training values, used in place of NaN.</summary>
    public double FillValue { get; }

    /// <summary>Gets the scaler fitted on the filled column, or null for mean filling alone.</summary>
    public FittedStandardizer? Standardizer { get; }

    internal override double[] Prepare(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var values = NumericFeature.Read(data, (ColumnRef<double>)Source, sourceRows, nameof(data));
        if (values.Overlaps(destination))
        {
            throw new ArgumentException($"The destination overlaps predictor '{Source.Name}'.", nameof(destination));
        }

        var buffer = new double[values.Length];
        NumericFeature.Fill(values, buffer, FillValue);
        Standardizer?.TransformColumn(buffer, Source.Name, sourceRows);
        return buffer;
    }
}
