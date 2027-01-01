// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A mean and two limits for each row, with what the limits say.</summary>
/// <remarks>
/// <para>
/// The limits show how uncertain the mean of a row is. A single new observation varies more, because it also differs from its
/// mean. Each interval is for one row alone, so the level does not hold for all rows together.
/// </para>
/// <see cref="Means"/>, <see cref="Lower"/> and <see cref="Upper"/> have one number for each row of the frame, in its order. All
/// three are NaN for a row with a missing value.
/// </remarks>
public sealed class PredictedIntervals
{
    private readonly double[] _means;
    private readonly double[] _lower;
    private readonly double[] _upper;

    internal PredictedIntervals(int rowCount, double level, PredictionScale scale, IntervalKind kind)
    {
        _means = new double[rowCount];
        _lower = new double[rowCount];
        _upper = new double[rowCount];
        Level = level;
        Scale = scale;
        Kind = kind;
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _means.Length;

    /// <summary>Gets the predictions, which are those of <see cref="RegressionPredictor.Predict(DataFrames.IReadOnlyDataFrame, PredictionScale)"/>.</summary>
    /// <remarks>
    /// A mean is usually not in the middle of its interval. The average of skewed draws can even lie outside the limits at a low
    /// level.
    /// </remarks>
    public ReadOnlySpan<double> Means => _means;

    /// <summary>Gets the lower limits.</summary>
    public ReadOnlySpan<double> Lower => _lower;

    /// <summary>Gets the upper limits. The limit of an estimate is infinite if it is too large for a double.</summary>
    public ReadOnlySpan<double> Upper => _upper;

    /// <summary>Gets the level that the caller chose, between 0 and 1.</summary>
    public double Level { get; }

    /// <summary>Gets the scale of the means and the limits.</summary>
    public PredictionScale Scale { get; }

    /// <summary>Gets what the level says. It depends on the kind of fit that the predictor came from.</summary>
    public IntervalKind Kind { get; }

    internal void Set(int row, double mean, double lower, double upper) =>
        (_means[row], _lower[row], _upper[row]) = (mean, lower, upper);
}
