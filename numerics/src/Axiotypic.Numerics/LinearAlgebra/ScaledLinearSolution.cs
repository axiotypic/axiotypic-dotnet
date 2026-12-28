// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>
/// A linear system solution for evaluating dot products even when individual solution entries
/// would overflow or lose precision at the subnormal limit. The solution owns its storage.
/// </summary>
public sealed class ScaledLinearSolution
{
    private readonly double[] _values;
    private readonly int[]? _exponents;
    private readonly double _maxMagnitude;

    internal ScaledLinearSolution(double[] values, int[]? exponents)
    {
        _values = values;
        _exponents = exponents;
        if (exponents is null)
        {
            _maxMagnitude = VectorKernels.MaxAbs(values);
        }
    }

    /// <summary>Number of entries in the solution.</summary>
    public int Length => _values.Length;

    /// <summary>
    /// Returns one entry as Value × 2^Exponent without narrowing its range. The value need
    /// not be normalized. Use the exponent when multiplying by another scaled quantity.
    /// </summary>
    public (double Value, int Exponent) GetComponent(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
        return (_values[index], _exponents?[index] ?? 0);
    }

    /// <summary>Computes the dot product with a finite vector of the same length.</summary>
    /// <exception cref="OverflowException">The result exceeds the range of double precision.</exception>
    public double Dot(ReadOnlySpan<double> vector) => Dot(vector, 1);

    /// <summary>
    /// Multiplies the dot product by a finite scale, retaining the exponent when the unscaled
    /// result would overflow or underflow.
    /// </summary>
    /// <exception cref="OverflowException">The scaled result exceeds the range of double precision.</exception>
    public double Dot(ReadOnlySpan<double> vector, double scale)
    {
        if (!double.IsFinite(scale))
        {
            throw new ArgumentOutOfRangeException(nameof(scale));
        }

        if (vector.Length != Length)
        {
            throw new NumericsArgumentException("The vector length must match the solution.", nameof(vector));
        }

        return DenseMatrix.CheckResult(DotOrInfinity(vector, scale));
    }

    // The caller has checked the dimensions and scale. Keep infinity available
    // to callers that can refine the solve before deciding whether it overflowed.
    internal double DotOrInfinity(ReadOnlySpan<double> vector, double scale)
    {
        if (TryDotFast(vector, scale, out var result))
        {
            return result;
        }

        // A tiny solution entry multiplied by a large vector entry can be significant.
        // Apply each exponent inside the sum, rounding only the final dot product.
        var sum = new ExactProductSum();
        for (var i = 0; i < Length; i++)
        {
            if (!double.IsFinite(vector[i]))
            {
                throw new NumericsArgumentException("All vector entries must be finite.", nameof(vector));
            }

            sum.AddProduct(_values[i], vector[i], _exponents?[i] ?? 0);
        }

        if (scale != 1)
        {
            sum.Multiply(scale);
        }

        return sum.GetSum();
    }

    // Call after validating the dimensions and scale. A caller that computed the vector
    // can retry from its original inputs if the rounded elements lost significant bits.
    internal bool TryDotFast(ReadOnlySpan<double> vector, double scale, out double result)
    {
        if (_exponents is null)
        {
            var dot = TensorPrimitives.Dot<double>(_values, vector);
            var scaled = dot * scale;
            // Rounding the sum or a product before scaling can hide overflow.
            // Recompute the top of the range exactly, even for a unit scale.
            if (double.IsNormal(dot) && double.IsNormal(scaled) && Math.Abs(scaled) < double.MaxValue / 2 &&
                (Math.Abs(dot) > DenseMatrix.SmallProductSum || !HasUnderflow(vector)) &&
                !HasCancellation(vector, dot))
            {
                result = scaled;
                return true;
            }
        }

        result = default;
        return false;
    }

    // A small normal sum needs a second look only if some nonzero products may have
    // rounded in the subnormal range. Keep the common case of small weights allocation-free.
    private bool HasUnderflow(ReadOnlySpan<double> vector)
    {
        for (var i = 0; i < vector.Length; i++)
        {
            if (_values[i] != 0 && vector[i] != 0 && !double.IsNormal(_values[i] * vector[i]))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasCancellation(ReadOnlySpan<double> vector, double result)
    {
        // Retry when opposing products cost about half the significand, even if the result
        // is normal. A vectorized upper bound usually rules this out without a scalar pass.
        var bound = _maxMagnitude * TensorPrimitives.SumOfMagnitudes(vector);
        if (Math.Abs(result) > Math.ScaleB(bound, -26))
        {
            return false;
        }

        // A large weight may be paired with a tiny or zero entry.
        double absoluteSum = 0;
        for (var i = 0; i < vector.Length; i++)
        {
            absoluteSum = Math.FusedMultiplyAdd(Math.Abs(_values[i]), Math.Abs(vector[i]), absoluteSum);
        }

        return Math.Abs(result) <= Math.ScaleB(absoluteSum, -26);
    }
}
