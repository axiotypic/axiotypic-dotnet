// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Holds the fill value and optional scaling learned for one numeric predictor on training rows.</summary>
/// <remarks>
/// Each prepared value is <c>(x − Center) / Scale</c>, where <c>x</c> is the recorded value, or
/// <see cref="FillValue"/> in place of NaN.
/// </remarks>
public sealed class FittedNumericFeature : FittedFeature
{
    internal FittedNumericFeature(ColumnRef<double> source, bool fillsWithMedian, double fillValue,
        NumericScaling scaling = NumericScaling.None, FittedStandardizer? scaler = null)
        : base(source) =>
        (FillsWithMedian, FillValue, Scaling, Scaler) = (fillsWithMedian, fillValue, scaling, scaler);

    // Every rule subtracts a center and divides by a scale, so all of them use the arithmetic of a standardizer.
    internal FittedStandardizer? Scaler { get; }

    // Predictions need only the value. A saved file also says which rule gave it.
    internal bool FillsWithMedian { get; }

    /// <summary>Gets the mean or median of the observed training values in the original units. It replaces NaN before scaling.</summary>
    public double FillValue { get; }

    /// <summary>Gets the scaling rule that follows filling.</summary>
    public NumericScaling Scaling { get; }

    /// <summary>Gets the number to subtract after filling, in the original units.</summary>
    /// <remarks>It is the mean, minimum or median of the filled training values, depending on
    /// <see cref="Scaling"/>. Without scaling it is 0. This is the nearest double. Scaling also uses the part
    /// that rounding loses, as when a median lies between two neighboring doubles.</remarks>
    public double Center => Scaler?.Means[0] ?? 0;

    /// <summary>Gets the positive number to divide by after subtracting <see cref="Center"/>, in the original units.</summary>
    /// <remarks>It is the population standard deviation, range or interquartile range of the filled training
    /// values, depending on <see cref="Scaling"/>. It is 1 for a constant column and without scaling. This is the
    /// nearest double. Scaling uses more digits if the number is too small to hold them.</remarks>
    public double Scale => Scaler?.Scales[0] ?? 1;

    /// <summary>Gets the standardizer fitted to this one column after filling, or null for any other
    /// <see cref="Scaling"/> rule.</summary>
    /// <remarks>The center and scale are at index zero in <c>Means</c> and <c>Scales</c>,
    /// even if this predictor appears later in the plan. Use the fitted encoder to transform
    /// new rows so that it also applies the stored rounding corrections.</remarks>
    public FittedStandardizer? Standardizer => Scaling == NumericScaling.Standardize ? Scaler : null;

    internal override double[] Prepare(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var values = NumericFeature.Read(data, (ColumnRef<double>)Source, sourceRows, nameof(data));
        if (values.Overlaps(destination))
        {
            throw new ArgumentException($"The destination overlaps predictor '{Source.Name}'.", nameof(destination));
        }

        var buffer = new double[values.Length];
        NumericFeature.Fill(values, buffer, FillValue);
        Scaler?.TransformColumn(buffer, Source.Name, sourceRows);
        return buffer;
    }
}
