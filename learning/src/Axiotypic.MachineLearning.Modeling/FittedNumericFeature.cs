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
    internal FittedNumericFeature(ColumnRef<double> source, bool fillsWithMedian, double fillValue)
        : this(source, fillsWithMedian, fillValue, NumericScaling.None, 0, 1)
    {
    }

    internal FittedNumericFeature(ColumnRef<double> source, bool fillsWithMedian, double fillValue, FittedStandardizer standardizer)
        : this(source, fillsWithMedian, fillValue, NumericScaling.Standardize, standardizer.Means[0], standardizer.Scales[0]) =>
        Standardizer = standardizer;

    internal FittedNumericFeature(ColumnRef<double> source, bool fillsWithMedian, double fillValue, NumericScaling scaling,
        double center, double scale)
        : base(source) =>
        (FillsWithMedian, FillValue, Scaling, Center, Scale) = (fillsWithMedian, fillValue, scaling, center, scale);

    // Predictions need only the value. A saved file also says which rule gave it.
    internal bool FillsWithMedian { get; }

    /// <summary>Gets the mean or median of the observed training values in the original units. It replaces NaN before scaling.</summary>
    public double FillValue { get; }

    /// <summary>Gets the scaling rule that follows filling.</summary>
    public NumericScaling Scaling { get; }

    /// <summary>Gets the number to subtract after filling, in the original units.</summary>
    /// <remarks>It is the mean, minimum or median of the filled training values, depending on
    /// <see cref="Scaling"/>. Without scaling it is 0.</remarks>
    public double Center { get; }

    /// <summary>Gets the positive number to divide by after subtracting <see cref="Center"/>, in the original units.</summary>
    /// <remarks>It is the population standard deviation, range or interquartile range of the filled training
    /// values, depending on <see cref="Scaling"/>. It is 1 for a constant column and without scaling.</remarks>
    public double Scale { get; }

    /// <summary>Gets the standardizer fitted to this one column after filling, or null for any other
    /// <see cref="Scaling"/> rule.</summary>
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
        ApplyScaling(buffer, sourceRows);
        return buffer;
    }

    /// <summary>Scales filled values in place.</summary>
    internal void ApplyScaling(Span<double> filled, int[]? sourceRows)
    {
        if (Standardizer is not null)
        {
            Standardizer.TransformColumn(filled, Source.Name, sourceRows);
            return;
        }

        if (Scaling == NumericScaling.None)
        {
            return;
        }

        for (var row = 0; row < filled.Length; row++)
        {
            // Subtracting finite numbers of opposite signs can overflow before scaling.
            var delta = filled[row] - Center;
            var result = double.IsFinite(delta)
                ? delta / Scale
                : 2 * (((filled[row] * 0.5) - (Center * 0.5)) / Scale);
            filled[row] = double.IsFinite(result)
                ? result
                : throw new OverflowException(
                    $"Scaled value of '{Source.Name}' at row {sourceRows?[row] ?? row} is outside the finite double range.");
        }
    }
}
