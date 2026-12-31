// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Estimates with their joint large-sample covariance. If a sampling plan fixes totals, the covariance allows for
/// them.</summary>
public sealed class TableEstimate
{
    // The largest standard error that counts as rounding, as a share of the size of the terms that cancel in it. Rounding
    // reached 6e-13 in tables of up to 960 cells with counts from 1 to 1e8. A cell with a fitted count of 1 in a total of 1e10
    // still has a share of 1e-5.
    private const double Rounding = 1e-10;

    private readonly double[] _values;
    private readonly double[] _errors;
    private readonly double[] _covariance;

    /// <summary>Forms the covariance from one row of independent directions for each value.</summary>
    /// <param name="values">The estimates. This instance keeps the array.</param>
    /// <param name="rows">The rows, one after the other. Those that hold only rounding become zero.</param>
    /// <param name="sizes">The size of the terms that make each row, or nothing if no terms cancel in the rows.</param>
    /// <param name="rounding">The largest length of a row that counts as rounding, as a share of its size.</param>
    /// <exception cref="OverflowException">A value or a variance is not finite.</exception>
    internal TableEstimate(double[] values, double[] rows, ReadOnlySpan<double> sizes, double rounding = Rounding)
    {
        _values = values;
        _errors = new double[values.Length];
        _covariance = new double[checked(values.Length * values.Length)];
        var width = rows.Length / values.Length;
        for (var i = 0; i < values.Length; i++)
        {
            var row = rows.AsSpan(i * width, width);
            foreach (var value in row)
                _errors[i] = double.Hypot(_errors[i], value);

            // An infinite length is below a share of an infinite size, so check this first.
            if (!double.IsFinite(values[i]) || !double.IsFinite(_errors[i] * _errors[i]))
                throw new OverflowException($"Estimate {i} or its variance is outside the range of a double.");

            if (!sizes.IsEmpty && _errors[i] <= rounding * sizes[i])
            {
                _errors[i] = 0;
                row.Clear();
            }

            _covariance[(i * values.Length) + i] = _errors[i] * _errors[i];
            for (var j = 0; j < i; j++)
            {
                _covariance[(i * values.Length) + j] = _covariance[(j * values.Length) + i] =
                    PinnedPrimitives.Dot(row, rows.AsSpan(j * width, width));
            }
        }
    }

    // A contrast fixed at zero has no sampling directions.
    internal TableEstimate(int count)
    {
        _values = new double[count];
        _errors = new double[count];
        _covariance = new double[checked(count * count)];
    }

    /// <summary>Gets the estimates in the order of the request.</summary>
    public ReadOnlySpan<double> Values => _values;

    /// <summary>Gets the joint covariance of the estimates.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [_values.Length, _values.Length]);

    /// <summary>Gets one estimate with its standard error, a two-sided normal test against zero and its intervals.</summary>
    /// <remarks>
    /// The statistic and p-value are NaN when the standard error is zero. This can happen when the plan or model fixes
    /// the value, when the derivatives vanish or when rounding hides a small standard error.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such estimate.</exception>
    public MarginalEstimate this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _values.Length);
            var error = _errors[index];
            var statistic = error == 0 ? double.NaN : _values[index] / error;
            var probability = error == 0 ? double.NaN : 2 * NormalDistribution.Standard.UpperProbability(Math.Abs(statistic));
            return new MarginalEstimate(_values[index], error, statistic, null, probability);
        }
    }
}
