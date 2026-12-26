// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Applies the training scales to another sparse matrix.</summary>
public sealed class FittedSparseScaler
{
    private readonly double[] _scales;
    private readonly double[] _factors;

    internal FittedSparseScaler(double[] scales)
    {
        _scales = scales;
        _factors = new double[scales.Length];
        TensorPrimitives.Divide(1, scales, _factors);
    }

    /// <summary>Number of training features.</summary>
    public int FeatureCount => _scales.Length;

    /// <summary>Population standard deviations of the training columns, with scale one for constant columns.</summary>
    public ReadOnlySpan<double> Scales => _scales;

    /// <summary>Divides each value by the scale of its column and returns the result as a new matrix.</summary>
    /// <remarks>The result stores the same entries as the input, so every other value stays zero. Each value is
    /// multiplied by the rounded reciprocal of the scale, so its last digit can differ from that of a division.</remarks>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public SparseMatrix<double> Transform(SparseMatrix<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        SparseData.CheckFeatures(features, FeatureCount);
        return TransformValidated(features);
    }

    internal SparseMatrix<double> TransformValidated(SparseMatrix<double> features)
    {
        var scaled = features.ScaleColumns(_factors);
        if (SparseData.FindNonfinite(scaled) is var (row, column))
        {
            throw new OverflowException($"Scaled value at row {row}, column {column} is outside the finite double range.");
        }

        return scaled;
    }
}
