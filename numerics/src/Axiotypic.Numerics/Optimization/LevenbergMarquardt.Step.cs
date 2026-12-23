// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

public static partial class LevenbergMarquardt
{
    // Solve min ||R z - b|| with ||z|| <= radius in scaled, pivoted coordinates.
    // Add rows sqrt(lambda) I to R, eliminating them by orthogonal rotations.
    // Rejected trial steps reuse the same factorization of the tall Jacobian.
    private static double ComputeStep(ReadOnlySpan<double> r, ReadOnlySpan<double> rhs, double radius,
        Span<double> triangle, Span<double> step, Span<double> work, out double predicted)
    {
        var n = step.Length;
        var rows = r.Length / n;
        var threshold = n * DoubleConstants.MachineEpsilon * Math.Abs(r[0]);
        var fullRank = rows == n && Math.Abs(r[^1]) > threshold;
        double norm;

        // 1 / ||z|| is a concave function of lambda, so Newton's method approaches the root of
        // 1 / ||z|| - 1 / radius from below without passing it. A step from above the root can pass zero,
        // which leaves only bisection. Start below the root. Without full rank, start with just enough
        // damping to hide the rounding errors in dependent columns. The first diagonal entry is the largest.
        // Its square underflows if the Jacobian has almost vanished, and zero damping would divide by zero.
        var damping = Math.Max(1e-12 * r[0] * r[0], double.Epsilon);
        if (fullRank)
        {
            rhs.CopyTo(step);
            Substitute(r, step);
            norm = DenseMatrix.Norm(step);
            if (norm <= radius && double.IsFinite(norm))
            {
                predicted = TensorPrimitives.Dot(rhs, rhs);
                return norm;
            }

            var first = NewtonStep(r, step, norm, radius, work);
            if (first > 0 && double.IsFinite(first))
            {
                damping = first;
            }
        }

        // ||A^T b|| / radius bounds lambda above.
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

            var next = damping + NewtonStep(triangle, step, norm, radius, work);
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

    // The change in lambda that Newton's method makes toward ||z|| = radius. The derivative of
    // 1 / ||z|| follows from one solve with the transposed factor.
    private static double NewtonStep(ReadOnlySpan<double> triangle, ReadOnlySpan<double> step, double norm,
        double radius, Span<double> work)
    {
        var n = step.Length;
        for (var i = 0; i < n; i++)
        {
            var value = step[i] / norm;
            for (var j = 0; j < i; j++)
            {
                value -= triangle[j * n + i] * work[j];
            }

            work[i] = value / triangle[i * n + i];
        }

        return (norm / radius - 1) / TensorPrimitives.Dot<double>(work, work);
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
