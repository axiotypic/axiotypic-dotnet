// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>How the readings y of one period depend on the state x, as Hx + b + e.</summary>
/// <remarks>
/// The error e is normal with mean zero. The errors of one period can be correlated with each other. They are independent
/// of the state and of the errors of every other period. The measurement copies its inputs and never changes, so one
/// instance can serve many periods.
/// </remarks>
public sealed class StateMeasurement
{
    private readonly double[] _design;
    private readonly double[] _offset;
    private readonly double[] _errorCovariance;

    /// <summary>Copies the settings of a measurement.</summary>
    /// <param name="design">
    /// The matrix H, with a row for each of the d readings and a column for each entry of the state.
    /// </param>
    /// <param name="offset">The known vector b, of length d. Use zeros if there is none.</param>
    /// <param name="errorCovariance">
    /// The d by d covariance of e. It can be singular, and zero for exact readings.
    /// </param>
    /// <exception cref="ArgumentException">
    /// An input is empty, has the wrong shape or has an entry that is not finite. A covariance is too large for an
    /// array, lacks symmetry or is not positive semidefinite within rounding.
    /// </exception>
    public StateMeasurement(in ReadOnlyTensorSpan<double> design, ReadOnlySpan<double> offset,
        in ReadOnlyTensorSpan<double> errorCovariance)
    {
        (ObservationLength, StateLength) = FilterInput.Shape(design);
        _design = DenseMatrix.Copy(design, ObservationLength, StateLength);
        _offset = FilterInput.CopyVector(offset, ObservationLength);
        _errorCovariance = FilterInput.CopyCovariance(errorCovariance, ObservationLength);
    }

    /// <summary>Gets the number of entries in the state.</summary>
    public int StateLength { get; }

    /// <summary>Gets the number of readings in a period, counting missing ones.</summary>
    public int ObservationLength { get; }

    /// <summary>Gets a view of the matrix H.</summary>
    public ReadOnlyTensorSpan<double> Design => new(_design, [ObservationLength, StateLength]);

    /// <summary>Gets a view of the known vector b.</summary>
    public ReadOnlySpan<double> Offset => _offset;

    /// <summary>Gets a view of the covariance of the errors e.</summary>
    public ReadOnlyTensorSpan<double> ErrorCovariance => new(_errorCovariance, [ObservationLength, ObservationLength]);

    // Keep the chosen rows of H and b, and the same rows and columns of R. The other readings then have no effect.
    internal (double[] Design, double[] Offset, double[] ErrorCovariance) Select(ReadOnlySpan<int> rows)
    {
        var count = rows.Length;
        var design = new double[count * StateLength];
        var offset = new double[count];
        var errorCovariance = new double[count * count];
        for (var i = 0; i < count; i++)
        {
            _design.AsSpan(rows[i] * StateLength, StateLength).CopyTo(design.AsSpan(i * StateLength));
            offset[i] = _offset[rows[i]];
            for (var j = 0; j < count; j++)
            {
                errorCovariance[i * count + j] = _errorCovariance[rows[i] * ObservationLength + rows[j]];
            }
        }

        return (design, offset, errorCovariance);
    }
}
