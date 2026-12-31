// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

// A curve maps independent normals z to Lz. A marginal factor integrates out
// that curve and evaluates the joint density of the observed residual vector.
internal sealed class GaussianProcessNode(string name, double[] inputs, GaussianProcessKernel kernel, double jitter, bool latent)
{
    internal bool Repeated { get; } = !latent && CurveInputs.HasRepeats(inputs);
    internal double[] Inputs => inputs;
    internal GaussianProcessKernel Kernel => kernel;
    internal double Jitter => jitter;
    internal bool Latent => latent;
    // The factor, with the exponentials of the covariance above its diagonal, and then the whitened residuals. The
    // check of a saved density reads the residuals from the last values.
    internal int WorkspaceLength { get; } = checked(inputs.Length * inputs.Length + inputs.Length);

    internal string FailureMessage =>
        $"Cannot factor the covariance of Gaussian process '{name}'. Check the kernel parameters or supply explicit jitter.";

    private bool TryFactor(ReadOnlySpan<double> parameters, Span<double> lower)
    {
        var noise = latent ? 0 : parameters[2];
        return noise >= 0 && (!Repeated || noise + jitter > 0) &&
            GaussianProcessFactor.TryFactor(inputs, kernel, parameters[0], parameters[1], noise + jitter, lower);
    }

    // Replicate the joint training response at a parameter draw, independently of the observed data.
    internal void Generate(ReadOnlySpan<double> parameters, Span<double> work, Span<double> values, IRandomSource rng,
        int chain, int draw)
    {
        var n = inputs.Length;
        var lower = work[..(n * n)];
        if (!TryFactor(parameters, lower))
        {
            throw new ArithmeticException($"{FailureMessage} Failed at chain {chain}, draw {draw}.");
        }

        var z = work[(n * n)..];
        for (var i = 0; i < n; i++)
        {
            z[i] = NormalDistribution.Standard.Sample(rng);
            values[i] += PinnedPrimitives.Dot(lower.Slice(i * n, i + 1), z[..(i + 1)]);
        }
    }

    internal void Forward(ReadOnlySpan<double> x, ReadOnlySpan<double> parameters, Span<double> work, Span<double> output)
    {
        var n = inputs.Length;
        var lower = work[..(n * n)];
        if (!TryFactor(parameters, lower))
        {
            output.Fill(double.NaN);
            return;
        }

        if (latent)
        {
            for (var i = 0; i < n; i++)
            {
                output[i] = PinnedPrimitives.Dot(lower.Slice(i * n, i + 1), x[..(i + 1)]);
            }
        }
        else
        {
            var whitened = work[(n * n)..];
            GaussianProcessFactor.SolveLower(lower, x, whitened);
            output[0] = GaussianProcessFactor.LogLikelihood(lower, whitened);
        }
    }

    internal void Reverse(ReadOnlySpan<double> x, ReadOnlySpan<double> parameters, ReadOnlySpan<double> work,
        ReadOnlySpan<double> upstream, Span<double> scratch, Span<double> dx, Span<double> dp)
    {
        var n = inputs.Length;
        var lower = work[..(n * n)];
        var adjoint = scratch[..(n * n)];
        var adjointPower = 0;
        if (latent)
        {
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    dx[j] += lower[i * n + j] * upstream[i];
                    adjoint[i * n + j] = upstream[i] * x[j];
                }
            }
        }
        else
        {
            // v = L^-1 r, alpha = L^-T v. The score for r is -alpha and the
            // lower-triangle score for L is alpha v' - diag(1 / diag(L)).
            var whitened = work[(n * n)..];
            var alpha = scratch[(n * n)..];
            whitened.CopyTo(alpha);
            GaussianProcessFactor.SolveTranspose(lower, alpha);

            // A product in the score can overflow before the diagonal sensitivity
            // takes its factor of 1/2. The recurrence is linear in the whole score,
            // so remove a common power of two until it has finished.
            // Include the inverse pivot as well as the residuals. A zero residual
            // still leaves a diagonal score proportional to the inverse pivot squared.
            var largest = 1.0;
            for (var i = 0; i < n; i++)
            {
                dx[i] -= upstream[0] * alpha[i];
                var inverse = 1 / lower[i * n + i];
                adjoint[i * n + i] = inverse;
                largest = Math.Max(largest, Math.Max(inverse, Math.Max(Math.Abs(alpha[i]), Math.Abs(whitened[i]))));
            }

            if (double.IsFinite(largest) && double.IsFinite(upstream[0]))
            {
                var productPower = 2 * (Math.ILogB(largest) + 1);
                var weightPower = Math.Max(0, Math.ILogB(Math.Abs(upstream[0])) + 1);
                adjointPower = Math.Max(0, productPower + weightPower - 1023);
            }

            for (var i = 0; i < n; i++)
            {
                var coefficient = alpha[i];
                var diagonal = adjoint[i * n + i];
                if (adjointPower != 0)
                {
                    coefficient = Math.ScaleB(coefficient, -adjointPower);
                    diagonal = Math.ScaleB(diagonal, -adjointPower);
                }

                for (var j = 0; j <= i; j++)
                {
                    adjoint[i * n + j] = upstream[0] * (coefficient * whitened[j] - (i == j ? diagonal : 0));
                }
            }
        }

        if (dp.IsEmpty)
        {
            return;
        }

        // Reverse the scalar Cholesky recurrence, counting each symmetric
        // covariance pair once. See Murray (2016), arXiv:1602.07527.
        // Take four rows at a time, from the last. Each element still gets its terms in the order of the plain
        // recurrence, one row after the other, so the result has the same bits.
        for (var last = n - 1; last >= 0; last -= Block)
        {
            // The sensitivity to each covariance replaces its adjoint, which has no further use.
            var first = Math.Max(0, last - Block + 1);
            for (var i = last; i >= first; i--)
            {
                for (var j = i; j >= first; j--)
                {
                    var sensitivity = adjoint[i * n + j] / lower[j * n + j];
                    if (i == j)
                    {
                        sensitivity *= 0.5;
                    }
                    else
                    {
                        adjoint[j * n + j] -= sensitivity * lower[i * n + j];
                    }

                    // On the diagonal both lines update the same row, which counts the pair twice.
                    var factor = -sensitivity;
                    var weight = new ReadOnlySpan<double>(in factor);
                    VectorKernels.AccumulateProduct(adjoint.Slice(i * n, j), lower.Slice(j * n, j), weight);
                    VectorKernels.AccumulateProduct(adjoint.Slice(j * n, j), lower.Slice(i * n, j), weight);
                    adjoint[i * n + j] = sensitivity;
                }
            }

            // Only the block that ends at row 0 can have fewer than four rows, and no column comes before it.
            for (var j = first - 1; j >= 0; j--)
            {
                ReverseColumn(lower, adjoint, n, first, j);
            }

            for (var i = last; i >= first; i--)
            {
                for (var j = i; j >= 0; j--)
                {
                    // Above the diagonal the factor holds the exponential, or NaN for the tail calculation.
                    var sensitivity = adjoint[i * n + j];
                    if (adjointPower != 0)
                    {
                        sensitivity = Math.ScaleB(sensitivity, adjointPower);
                    }

                    if (i == j)
                    {
                        dp[1] += sensitivity;
                        if (!latent)
                        {
                            dp[2] += sensitivity;
                        }

                        continue;
                    }

                    var decay = lower[j * n + i];
                    if (double.IsNaN(decay))
                    {
                        var tail = StationaryCovariance.TailDerivatives(kernel, inputs[i], inputs[j], parameters[0],
                            parameters[1], sensitivity);
                        dp[0] += tail.LengthScale;
                        dp[1] += tail.Variance;
                        continue;
                    }

                    var correlation = StationaryCovariance.Correlation(kernel, inputs[i], inputs[j], parameters[0], ref decay,
                        out var slope);
                    dp[0] += sensitivity * slope * parameters[1] / parameters[0];
                    dp[1] += sensitivity * correlation;
                }
            }
        }
    }

    private const int Block = 4;

    // Finds the sensitivities x to w of four rows at a column before them. Then subtracts the terms of these four pairs
    // from the rest of the rows, and from the row of the column. The last row comes first, as in the plain recurrence.
    private static void ReverseColumn(ReadOnlySpan<double> lower, Span<double> adjoint, int n, int first, int j)
    {
        var length = j + 1;
        var a = adjoint.Slice((first + 3) * n, length);
        var b = adjoint.Slice((first + 2) * n, length);
        var c = adjoint.Slice((first + 1) * n, length);
        var d = adjoint.Slice(first * n, length);
        var p = lower.Slice((first + 3) * n, length);
        var q = lower.Slice((first + 2) * n, length);
        var r = lower.Slice((first + 1) * n, length);
        var s = lower.Slice(first * n, length);
        var pivot = lower.Slice(j * n, length);
        var target = adjoint.Slice(j * n, length);
        var (x, y, z, w) = (a[j] / pivot[j], b[j] / pivot[j], c[j] / pivot[j], d[j] / pivot[j]);
        var k = 0;
        for (; k <= j - Vector<double>.Count; k += Vector<double>.Count)
        {
            var column = new Vector<double>(pivot[k..]);
            (new Vector<double>(a[k..]) - column * x).CopyTo(a[k..]);
            (new Vector<double>(b[k..]) - column * y).CopyTo(b[k..]);
            (new Vector<double>(c[k..]) - column * z).CopyTo(c[k..]);
            (new Vector<double>(d[k..]) - column * w).CopyTo(d[k..]);
            (new Vector<double>(target[k..]) - new Vector<double>(p[k..]) * x - new Vector<double>(q[k..]) * y
                - new Vector<double>(r[k..]) * z - new Vector<double>(s[k..]) * w).CopyTo(target[k..]);
        }

        for (; k < j; k++)
        {
            a[k] -= pivot[k] * x;
            b[k] -= pivot[k] * y;
            c[k] -= pivot[k] * z;
            d[k] -= pivot[k] * w;
            target[k] = target[k] - p[k] * x - q[k] * y - r[k] * z - s[k] * w;
        }

        target[j] = target[j] - p[j] * x - q[j] * y - r[j] * z - s[j] * w;
        (a[j], b[j], c[j], d[j]) = (x, y, z, w);
    }
}
