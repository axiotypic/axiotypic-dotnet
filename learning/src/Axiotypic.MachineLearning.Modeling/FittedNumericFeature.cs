// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Mean filling and optional population scaling learned on training rows.</summary>
public sealed class FittedNumericFeature : FittedFeature
{
    internal FittedNumericFeature(ColumnRef<double> source, double fillValue, FittedStandardizer? standardizer)
        : base(source) => (FillValue, Standardizer) = (fillValue, standardizer);

    /// <summary>Gets the mean of the observed training values in the original units. It replaces NaN before scaling.</summary>
    public double FillValue { get; }

    /// <summary>Gets the standardizer fitted to this one column after filling, or null if the branch only fills gaps.</summary>
    /// <remarks>The center and scale are at index zero in <c>Means</c> and <c>Scales</c>,
    /// even if this predictor appears later in the plan. Use the fitted encoder to transform
    /// new rows so that it also applies the stored rounding corrections.</remarks>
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
