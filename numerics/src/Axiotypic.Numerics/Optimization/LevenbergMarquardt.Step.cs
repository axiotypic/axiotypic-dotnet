// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

public static partial class LevenbergMarquardt
{
    // Solve min ||R z - b|| with ||z|| <= radius in scaled, pivoted coordinates.
    // Add rows sqrt(lambda) I to R, eliminating them by orthogonal rotations.
    // Rejected trial steps reuse the same factorisation of the tall Jacobian.
    private static double ComputeStep(ReadOnlySpan<double> r, ReadOnlySpan<double> rhs, double radius,
        Span<double> triangle, Span<double> step, Span<double> work, out double predicted)
    {
        var n = step.Length;
        var rows = r.Length / n;
        var threshold = n * DenseMatrix.MachineEpsilon * Math.Abs(r[0]);
        var fullRank = rows == n && Math.Abs(r[^1]) > threshold;
        if (fullRank)
        {
            rhs.CopyTo(step);
            Substitute(r, step);
            var length = DenseMatrix.Norm(step);
            if (length <= radius && double.IsFinite(length))
            {
                predicted = TensorPrimitives.Dot(rhs, rhs);
                return length;
            }
        }

        // ||A^T b|| / radius bounds lambda above. The derivative of 1 / ||z||
        // follows from one triangular solve with the current damped factor.
        work.Clear();
        for (var i = 0; i < rows; i++)
        {
            for (var j = i; j < n; j++)
            {
                work[j] += r[i * n + j] * rhs[i];
            }
        }

        double lower = 0;
        var upper = DenseMatrix.Norm(work) / radius;
        var damping = Math.Max(1e-14, 1e-3 * upper);
        double norm = 0;
        for (var attempt = 1; ; attempt++)
        {
            r.CopyTo(triangle);
            triangle[r.Length..].Clear();
            rhs.CopyTo(step);
            Augment(Math.Sqrt(damping), triangle, step, work);
            Substitute(triangle, step);
            norm = DenseMatrix.Norm(step);
            // With full rank the undamped step is longer than the radius, so a short step means that the
            // damping is too large. Only a rank-deficient Jacobian may have no step that reaches the radius.
            if (attempt == 20 || (norm <= 1.1 * radius && (norm >= 0.9 * radius || (!fullRank && lower == 0))))
            {
                break;
            }

            if (norm > radius)
            {
                lower = damping;
            }
            else
            {
                upper = damping;
            }

            for (var i = 0; i < n; i++)
            {
                var value = step[i] / norm;
                for (var j = 0; j < i; j++)
                {
                    value -= triangle[j * n + i] * work[j];
                }

                work[i] = value / triangle[i * n + i];
            }

            var next = damping + (norm / radius - 1) / TensorPrimitives.Dot<double>(work, work);
            damping = next > lower && next < upper ? next : lower + 0.5 * (upper - lower);
        }

        // The first-order condition gives the reduction in squared residual norm
        // as ||R z||² + 2 lambda ||z||². This avoids subtracting nearly equal costs.
        predicted = 2 * damping * norm * norm;
        for (var i = 0; i < rows; i++)
        {
            var value = TensorPrimitives.Dot<double>(r.Slice(i * n + i, n - i), step[i..]);
            predicted += value * value;
        }

        return norm;
    }

    private static void Substitute(ReadOnlySpan<double> triangle, Span<double> solution)
    {
        var n = solution.Length;
        for (var i = n - 1; i >= 0; i--)
        {
            var row = triangle.Slice(i * n, n);
            var value = solution[i];
            for (var j = i + 1; j < n; j++)
            {
                value = Math.FusedMultiplyAdd(-row[j], solution[j], value);
            }

            solution[i] = value / row[i];
        }
    }

    private static void Augment(double diagonal, Span<double> triangle, Span<double> rhs, Span<double> row)
    {
        var n = rhs.Length;
        for (var i = 0; i < n; i++)
        {
            row[i] = diagonal;
            row[(i + 1)..].Clear();
            double value = 0;
            for (var j = i; j < n; j++)
            {
                if (row[j] == 0)
                {
                    continue;
                }

                var top = triangle.Slice(j * n, n);
                var norm = double.Hypot(top[j], row[j]);
                var c = top[j] / norm;
                var s = row[j] / norm;
                top[j] = norm;
                for (var k = j + 1; k < n; k++)
                {
                    (top[k], row[k]) = (c * top[k] + s * row[k], c * row[k] - s * top[k]);
                }

                (rhs[j], value) = (c * rhs[j] + s * value, c * value - s * rhs[j]);
            }
        }
    }
}
