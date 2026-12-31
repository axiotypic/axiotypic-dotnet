// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>The prediction for each row in every draw of a posterior.</summary>
/// <remarks>
/// The spread of a row over the draws shows how uncertain its mean is. It leaves out the variation of single outcomes around
/// the mean. Draw <c>d</c> is the same draw in every row, so a calculation can combine rows draw by draw.
/// </remarks>
public sealed class PredictionDraws
{
    private readonly double[] _values;
    private readonly ReadOnlyMemory<double>? _weights;

    internal PredictionDraws(double[] values, int rowCount, int drawCount, PredictionScale scale, ReadOnlyMemory<double>? weights)
    {
        _values = values;
        _weights = weights;
        RowCount = rowCount;
        DrawCount = drawCount;
        Scale = scale;
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount { get; }

    /// <summary>Gets the number of draws.</summary>
    public int DrawCount { get; }

    /// <summary>Gets the scale of the numbers.</summary>
    public PredictionScale Scale { get; }

    /// <summary>Gets the prediction for one row in each draw, without a copy.</summary>
    /// <param name="row">The position of the row in the frame, from zero.</param>
    /// <returns>One number for each draw. All are NaN if the row has a missing value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public ReadOnlySpan<double> Row(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return _values.AsSpan(row * DrawCount, DrawCount);
    }

    /// <summary>Copies the weight of each draw. The weights are usually equal and sum to 1 within rounding error.</summary>
    /// <remarks>
    /// The draws of an updated posterior can have unequal weights. Use them in every summary of a row. For example, the average
    /// is the sum of each number times the weight of its draw, divided by the sum of the weights.
    /// </remarks>
    public double[] Weights()
    {
        if (_weights is { } weights)
        {
            return weights.ToArray();
        }

        var equal = new double[DrawCount];
        Array.Fill(equal, 1.0 / DrawCount);
        return equal;
    }
}
