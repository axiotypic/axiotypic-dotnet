// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>How the state x moves from one period to the next, as Fx + a + w.</summary>
/// <remarks>
/// The change w is normal with mean zero, and independent of the state and of every other error. The transition copies
/// its inputs and never changes, so one instance can serve many periods.
/// </remarks>
public sealed class StateTransition
{
    private readonly double[] _matrix;
    private readonly double[] _offset;
    private readonly double[] _processCovariance;

    /// <summary>Copies the settings of a move.</summary>
    /// <param name="matrix">
    /// The n by n matrix F. Row i says how entry i of the next state depends on each entry of this one.
    /// </param>
    /// <param name="offset">The known vector a, of length n. Use zeros if there is none.</param>
    /// <param name="processCovariance">
    /// The n by n covariance of w. It can be singular, and zero for a move without error.
    /// </param>
    /// <exception cref="ArgumentException">
    /// An input is empty, has the wrong shape or has an entry that is not finite. A covariance is too large for an
    /// array, lacks symmetry or is not positive semidefinite within rounding.
    /// </exception>
    public StateTransition(in ReadOnlyTensorSpan<double> matrix, ReadOnlySpan<double> offset,
        in ReadOnlyTensorSpan<double> processCovariance)
    {
        (StateLength, _) = FilterInput.Shape(matrix, square: true);
        _matrix = DenseMatrix.Copy(matrix, StateLength, StateLength);
        _offset = FilterInput.CopyVector(offset, StateLength);
        _processCovariance = FilterInput.CopyCovariance(processCovariance, StateLength);
    }

    /// <summary>Gets the number of entries in the state.</summary>
    public int StateLength { get; }

    /// <summary>Gets a view of the matrix F.</summary>
    public ReadOnlyTensorSpan<double> Matrix => new(_matrix, [StateLength, StateLength]);

    /// <summary>Gets a view of the known vector a.</summary>
    public ReadOnlySpan<double> Offset => _offset;

    /// <summary>Gets a view of the covariance of the change w.</summary>
    public ReadOnlyTensorSpan<double> ProcessCovariance => new(_processCovariance, [StateLength, StateLength]);

    // Fm + a, with each entry rounded once. An entry that does not fit in a double is infinite.
    internal double[] PredictMean(double[] mean)
    {
        var result = new double[StateLength];
        for (var i = 0; i < result.Length; i++)
        {
            var sum = new ExactProductSum();
            sum.AddProduct(_offset[i], 1);
            for (var j = 0; j < mean.Length; j++)
            {
                sum.AddProduct(_matrix[i * StateLength + j], mean[j]);
            }

            result[i] = sum.GetSum();
        }

        return result;
    }

    // FPFᵀ + Q, with each entry rounded once. Large entries of F can cancel, for example when they take the difference
    // of two quantities that move together. A rounded product would then leave a covariance that is not possible.
    internal double[] PredictCovariance(double[] covariance)
    {
        var n = StateLength;
        var result = new double[covariance.Length];
        var products = new ExactProductSum[n];
        for (var i = 0; i < n; i++)
        {
            for (var k = 0; k < n; k++)
            {
                products[k] = default;
                for (var j = 0; j < n; j++)
                {
                    products[k].AddProduct(_matrix[i * n + j], covariance[j * n + k]);
                }
            }

            for (var j = 0; j <= i; j++)
            {
                var sum = new ExactProductSum();
                sum.AddProduct(_processCovariance[i * n + j], 1);
                for (var k = 0; k < n; k++)
                {
                    var term = products[k];
                    term.Multiply(_matrix[j * n + k]);
                    sum.Add(term);
                }

                result[i * n + j] = result[j * n + i] = sum.GetSum();
            }
        }

        return result;
    }
}
