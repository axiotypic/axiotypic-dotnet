// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>One-sided Jacobi iteration on a tall matrix in column-major order.</summary>
/// <remarks>See Demmel and Veselić (1992), Algorithm 4.1, https://doi.org/10.1137/0613074.</remarks>
internal static partial class JacobiSvd
{
    // Each column is stored times a separate power of two. A common matrix
    // scale could erase a small, independent column before the first sweep.
    //
    // Only tests say whether to rotate in blocks. Otherwise the number of rows
    // and nonzero columns decides.
    public static Scaled[] Decompose(double[] work, int rows, int count, double[]? right, bool? inBlocks = null)
    {
        var norms = new Scaled[count];
        var nonzero = 0;
        for (var j = 0; j < count; j++)
        {
            norms[j] = Measure(work.AsSpan(j * rows, rows), 0);
            nonzero += norms[j].Value == 0 ? 0 : 1;
        }

        var tolerance = Tolerance(rows);
        if (!((inBlocks ?? IsFasterInBlocks(rows, nonzero)) && RotateInBlocks(work, rows, norms, right, tolerance)) &&
            !Sweep(work, rows, norms, right, tolerance))
        {
            throw new InvalidOperationException("The singular value decomposition did not converge.");
        }

        Sort(work, rows, norms, right);
        return norms;
    }

    private static double Tolerance(int rows) => DoubleConstants.MachineEpsilon * Math.Sqrt(rows);

    // Rotates each pair of columns in turn until none has a correlation above the tolerance.
    // Returns false if that takes too many sweeps.
    //
    // The products of columns are compensated here and in Measure. If many rows are equal, the error of a plain sum
    // grows with the number of rows. It can stay above the tolerance after the columns are orthogonal, so that the
    // sweeps never end, or hide a correlation that is above it.
    private static bool Sweep(Span<double> work, int rows, Scaled[] norms, Span<double> right, double tolerance)
    {
        var count = norms.Length;
        for (var sweep = 0; sweep < Jacobi.MaxSweeps; sweep++)
        {
            var changed = false;
            for (var p = 0; p < count - 1; p++)
            {
                for (var q = p + 1; q < count; q++)
                {
                    if (norms[p].Value == 0 || norms[q].Value == 0)
                    {
                        continue;
                    }

                    var x = work.Slice(p * rows, rows);
                    var y = work.Slice(q * rows, rows);
                    var correlation = CompensatedLanes.Dot(x, y) / (norms[p].Value * norms[q].Value);
                    if (Math.Abs(correlation) <= tolerance)
                    {
                        continue;
                    }

                    Rotate(x, y, norms, p, q, correlation, right);
                    changed = true;
                }
            }

            if (!changed)
            {
                return true;
            }
        }

        return false;
    }

    internal static Scaled Measure(Span<double> column, int exponent)
    {
        var square = CompensatedLanes.Dot(column, column);
        if (square is >= 1e-16 and <= 1e16)
        {
            return new(Math.Sqrt(square), exponent);
        }

        var maximum = VectorKernels.MaxAbs(column);
        if (maximum == 0)
        {
            return default;
        }

        var shift = Math.ILogB(maximum);
        for (var i = 0; i < column.Length; i++)
        {
            column[i] = Math.ScaleB(column[i], -shift);
        }

        var norm = new Scaled(Math.Sqrt(CompensatedLanes.Dot(column, column)), exponent + shift);
        return norm.Restore() == 0 ? default : norm;
    }

    private static void Rotate(Span<double> x, Span<double> y, Scaled[] norms,
        int p, int q, double correlation, Span<double> right)
    {
        var a = norms[p];
        var b = norms[q];
        var ratio = Math.ScaleB(a.Value / b.Value, a.Exponent - b.Exponent);
        var swap = ratio > 1;
        if (swap)
        {
            ratio = Math.ScaleB(b.Value / a.Value, b.Exponent - a.Exponent);
        }

        // For the smaller column first, t = ratio * factor. Keep the factor
        // separate so projecting off the larger column still works if t underflows.
        var delta = (1 - ratio) * (1 + ratio);
        var factor = 2 * correlation / (delta + double.Hypot(delta, 2 * correlation * ratio));
        var t = swap ? -ratio * factor : ratio * factor;
        var c = Jacobi.Cosine(t);
        if (a.Exponent == b.Exponent)
        {
            Jacobi.Rotate(x, y, c, t);
        }
        else
        {
            var tx = swap ? Math.ScaleB(t, b.Exponent - a.Exponent) : factor * (a.Value / b.Value);
            var ty = swap ? -factor * (b.Value / a.Value) : Math.ScaleB(t, a.Exponent - b.Exponent);
            for (var i = 0; i < x.Length; i++)
            {
                var u = x[i];
                var v = y[i];
                x[i] = c * (u - tx * v);
                y[i] = c * (v + ty * u);
            }
        }

        norms[p] = Measure(x, a.Exponent);
        norms[q] = Measure(y, b.Exponent);
        if (!right.IsEmpty)
        {
            var n = norms.Length;
            Jacobi.Rotate(right.Slice(p * n, n), right.Slice(q * n, n), c, t);
        }
    }

    private static void Sort(Span<double> work, int rows, Scaled[] norms, Span<double> right)
    {
        for (var i = 0; i < norms.Length; i++)
        {
            var index = i;
            for (var j = i + 1; j < norms.Length; j++)
            {
                if (norms[j].Restore() > norms[index].Restore())
                {
                    index = j;
                }
            }

            if (index != i)
            {
                (norms[index], norms[i]) = (norms[i], norms[index]);
                if (!right.IsEmpty)
                {
                    Jacobi.SwapColumns(work, rows, i, index);
                    Jacobi.SwapColumns(right, norms.Length, i, index);
                }
            }
        }
    }

    // Fill zero singular directions or extend a thin basis on demand. Two
    // modified Gram-Schmidt passes remove roundoff near the existing span.
    public static void CompleteBasis(double[] basis, int rows, int start, int count)
    {
        var axis = 0;
        for (var j = start; j < count; j++)
        {
            var next = basis.AsSpan(j * rows, rows);
            while (true)
            {
                next.Clear();
                next[axis++] = 1;
                for (var pass = 0; pass < 2; pass++)
                {
                    for (var k = 0; k < j; k++)
                    {
                        var previous = basis.AsSpan(k * rows, rows);
                        var dot = PinnedPrimitives.Dot<double>(next, previous);
                        PinnedPrimitives.MultiplyAdd<double>(previous, -dot, next, next);
                    }
                }

                var length = Math.Sqrt(PinnedPrimitives.Dot<double>(next, next));
                if (length > 0.1 / Math.Sqrt(rows))
                {
                    PinnedPrimitives.Divide<double>(next, length, next);
                    break;
                }
            }
        }
    }
}
