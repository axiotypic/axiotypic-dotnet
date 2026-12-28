// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Estimates the reciprocal condition number 1 / (‖A‖₁ ‖A⁻¹‖₁) from triangular factors of A.
/// </summary>
/// <remarks>
/// This is Algorithm 674 of N. J. Higham, https://doi.org/10.1145/50063.214386, which LAPACK also uses. Higham restates
/// it in section 1 of https://doi.org/10.1137/0911047. Each solve with a vector b shows that ‖A⁻¹‖₁ is at least
/// ‖A⁻¹b‖₁ / ‖b‖₁. The method climbs to a column of A⁻¹ whose sum is a local maximum. An estimate of ‖A⁻¹‖₁ is therefore
/// never too large, and the reciprocal is never too small, except by rounding.
/// </remarks>
internal static class ConditionEstimate
{
    // The most columns of the inverse to compute. LAPACK has the same limit.
    private const int MaxColumns = 4;

    // The right-hand sides are multiplied by a power of two near ‖A‖₁, so that the solutions show the condition number
    // whatever the units of A. The power stays between these limits. A larger one could make a product overflow, and a
    // smaller one could lose digits.
    private const int MinExponent = -900;
    private const int MaxExponent = 0;

    /// <summary>Returns the largest sum of the magnitudes in a column, which can exceed the range of double.</summary>
    /// <remarks>
    /// Every factorization needs this before it overwrites the matrix. The compiler must not inline it, because the
    /// loops of a caller can then become up to 20% slower.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Scaled Norm(ReadOnlySpan<double> matrix, int columns)
    {
        const int HeadroomExponent = 64;
        var norm = Norm(matrix, columns, 1);
        return double.IsFinite(norm) ? new Scaled(norm, 0)
            : new Scaled(Norm(matrix, columns, Math.ScaleB(1, -HeadroomExponent)), HeadroomExponent);
    }

    // Adds up a few columns at a time, so that their sums stay in a register.
    private static double Norm(ReadOnlySpan<double> matrix, int columns, double scale)
    {
        var width = Vector<double>.Count;
        var norm = 0.0;
        if (columns < width)
        {
            for (var j = 0; j < columns; j++)
            {
                var sum = 0.0;
                for (var index = j; index < matrix.Length; index += columns)
                {
                    sum += Math.Abs(matrix[index]) * scale;
                }

                norm = Math.Max(norm, sum);
            }

            return norm;
        }

        var norms = Vector<double>.Zero;
        for (var j = 0; j < columns; j += width)
        {
            // The last columns can include some from before. That does not change the largest sum.
            var sums = Vector<double>.Zero;
            for (var index = Math.Min(j, columns - width); index < matrix.Length; index += columns)
            {
                sums += Vector.Abs(new Vector<double>(matrix[index..])) * scale;
            }

            norms = Vector.Max(norms, sums);
        }

        for (var lane = 0; lane < width; lane++)
        {
            norm = Math.Max(norm, norms[lane]);
        }

        return norm;
    }

    /// <summary>Returns the estimate, or zero if the condition number would exceed the range of double.</summary>
    /// <remarks>
    /// If ‖A‖₁ is below two to the power <see cref="MinExponent"/>, the solves can overflow at a lower condition number.
    /// The lowest is 2⁸⁵⁰ (about 7e255), for the smallest ‖A‖₁. The result is then also zero.
    /// </remarks>
    /// <param name="factors">
    /// For LU, U with the multipliers of L below its diagonal. For Cholesky, L with its mirror image above the diagonal.
    /// No diagonal entry is zero.
    /// </param>
    /// <param name="order">The number of rows and columns.</param>
    /// <param name="norm">The 1-norm of A.</param>
    /// <param name="isSymmetric">True for Cholesky factors.</param>
    public static double GetReciprocal(ReadOnlySpan<double> factors, int order, Scaled norm, bool isSymmetric)
    {
        norm = norm.Normalize();
        var exponent = Math.Clamp(norm.Exponent, MinExponent, MaxExponent);
        var inverse = EstimateInverseNorm(factors, order, Math.ScaleB(1, exponent), isSymmetric);
        if (!double.IsFinite(inverse))
        {
            return 0;
        }

        // A smaller reciprocal can still be a subnormal number, but whether the solves reach it depends on the units.
        var reciprocal = new Scaled(1, exponent - norm.Exponent).Ratio(new Scaled(inverse, 0)) / norm.Value;
        return reciprocal < 1 / double.MaxValue ? 0 : Math.Min(reciprocal, 1);
    }

    // Returns the estimate of ‖A⁻¹‖₁ times the unit. It is not finite if a solve overflows. The row permutation of an LU
    // factorization reorders the columns of the inverse, which does not change the norm.
    private static double EstimateInverseNorm(ReadOnlySpan<double> factors, int order, double unit, bool isSymmetric)
    {
        using var buffer = new PooledBuffer<double>(2 * order);
        var x = buffer.Values[..order];
        var signs = buffer.Values[order..];
        x.Fill(unit / order);
        Solve(factors, x, isSymmetric);
        var estimate = PinnedPrimitives.SumOfMagnitudes<double>(x);
        if (order == 1 || !double.IsFinite(estimate))
        {
            return estimate;
        }

        signs.Clear();
        var column = -1;
        for (var i = 0; i < MaxColumns && UpdateSigns(x, signs); i++)
        {
            // The estimate is a convex function of the right-hand side, and this is its gradient. The largest entry
            // shows which column of the inverse to try next.
            PinnedPrimitives.Multiply(signs, unit, x);
            if (isSymmetric)
            {
                Solve(factors, x, isSymmetric);
            }
            else
            {
                SolveTransposed(factors, x);
            }

            var next = TensorPrimitives.IndexOfMaxMagnitude<double>(x);
            if (column >= 0 && Math.Abs(x[next]) == Math.Abs(x[column]))
            {
                break;
            }

            column = next;
            x.Clear();
            x[column] = unit;
            Solve(factors, x, isSymmetric);
            var sum = PinnedPrimitives.SumOfMagnitudes<double>(x);
            if (sum <= estimate)
            {
                break;
            }

            estimate = sum;
        }

        // Entries of the inverse can cancel in every step above. A vector with alternating signs guards against that. Its
        // magnitudes add up to the unit, so that the solution overflows only if the condition number does.
        for (var i = 0; i < order; i++)
        {
            var value = unit / (1.5 * order) * (1 + (double)i / (order - 1));
            x[i] = i % 2 == 0 ? value : -value;
        }

        Solve(factors, x, isSymmetric);
        return Math.Max(estimate, PinnedPrimitives.SumOfMagnitudes<double>(x));
    }

    // Returns whether any sign changed. A zero counts as positive.
    private static bool UpdateSigns(ReadOnlySpan<double> values, Span<double> signs)
    {
        var changed = false;
        for (var i = 0; i < values.Length; i++)
        {
            var sign = values[i] < 0 ? -1.0 : 1.0;
            changed |= sign != signs[i];
            signs[i] = sign;
        }

        return changed;
    }

    // These solves leave entries that are not finite, and accept the rounding that Triangular avoids at extreme scales.
    // An estimate needs only a few correct digits.
    private static void Solve(ReadOnlySpan<double> factors, Span<double> x, bool isSymmetric)
    {
        if (!isSymmetric)
        {
            SolveInOrder(factors, x);
            return;
        }

        var order = x.Length;
        for (var i = 0; i < order; i++)
        {
            var row = factors.Slice(i * order, order);
            x[i] = (x[i] - PinnedPrimitives.Dot(row[..i], x[..i])) / row[i];
        }

        for (var i = order - 1; i >= 0; i--)
        {
            var row = factors.Slice(i * order, order);
            x[i] = (x[i] - PinnedPrimitives.Dot(row[(i + 1)..], x[(i + 1)..])) / row[i];
        }
    }

    // Solves L U x = b. Entries of U can be far larger than those of A, and then large terms cancel. The small ones that
    // decide the result survive in this order, which LAPACK also uses. A vector sum has another order and can lose them.
    // Entries of a Cholesky factor are never larger than the square root of the largest entry of A.
    private static void SolveInOrder(ReadOnlySpan<double> factors, Span<double> x)
    {
        var order = x.Length;
        for (var i = 0; i < order; i++)
        {
            var row = factors.Slice(i * order, order);
            var sum = x[i];
            for (var j = 0; j < i; j++)
            {
                sum = Math.FusedMultiplyAdd(-row[j], x[j], sum);
            }

            x[i] = sum;
        }

        for (var i = order - 1; i >= 0; i--)
        {
            var row = factors.Slice(i * order, order);
            var sum = x[i];
            for (var j = order - 1; j > i; j--)
            {
                sum = Math.FusedMultiplyAdd(-row[j], x[j], sum);
            }

            x[i] = sum / row[i];
        }
    }

    // Solves Uᵀ Lᵀ x = b. Each entry leaves the equations after it once it is known, so that this also reads rows.
    private static void SolveTransposed(ReadOnlySpan<double> factors, Span<double> x)
    {
        var order = x.Length;
        for (var i = 0; i < order; i++)
        {
            var row = factors.Slice(i * order, order);
            x[i] /= row[i];
            VectorKernels.FusedMultiplyAdd(row[(i + 1)..], -x[i], x[(i + 1)..], x[(i + 1)..]);
        }

        for (var i = order - 1; i >= 0; i--)
        {
            VectorKernels.FusedMultiplyAdd(factors.Slice(i * order, i), -x[i], x[..i], x[..i]);
        }
    }
}
