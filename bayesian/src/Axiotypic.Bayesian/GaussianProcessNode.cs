// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

// A curve maps independent normals z to Lz. A marginal factor integrates out
// that curve and evaluates the joint density of the observed residual vector.
internal sealed class GaussianProcessNode(string name, double[] inputs, GaussianProcessKernel kernel, double jitter, bool latent)
{
    internal bool Repeated { get; } = !latent && inputs.Distinct().Count() != inputs.Length;
    internal double[] Inputs => inputs;
    internal GaussianProcessKernel Kernel => kernel;
    internal double Jitter => jitter;
    internal bool Latent => latent;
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
            values[i] += TensorPrimitives.Dot<double>(lower.Slice(i * n, i + 1), z[..(i + 1)]);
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
                output[i] = TensorPrimitives.Dot<double>(lower.Slice(i * n, i + 1), x[..(i + 1)]);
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
            for (var i = 0; i < n; i++)
            {
                dx[i] -= upstream[0] * alpha[i];
                for (var j = 0; j <= i; j++)
                {
                    var diagonal = i == j ? 1 / lower[i * n + i] : 0;
                    adjoint[i * n + j] = upstream[0] * (alpha[i] * whitened[j] - diagonal);
                }
            }
        }

        if (dp.IsEmpty)
        {
            return;
        }

        // Reverse the scalar Cholesky recurrence, counting each symmetric
        // covariance pair once. See Murray (2016), arXiv:1602.07527.
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = i; j >= 0; j--)
            {
                var sensitivity = adjoint[i * n + j] / lower[j * n + j];
                if (i == j)
                {
                    sensitivity *= 0.5;
                    if (!latent)
                    {
                        dp[2] += sensitivity;
                    }
                }
                else
                {
                    adjoint[j * n + j] -= sensitivity * lower[i * n + j];
                }

                // On the diagonal both lines update the same row, which counts the pair twice.
                var factor = -sensitivity;
                VectorKernels.AccumulateProduct(adjoint.Slice(i * n, j), lower.Slice(j * n, j), new ReadOnlySpan<double>(in factor));
                VectorKernels.AccumulateProduct(adjoint.Slice(j * n, j), lower.Slice(i * n, j), new ReadOnlySpan<double>(in factor));

                var correlation = StationaryCovariance.Correlation(kernel, inputs[i], inputs[j], parameters[0], out var slope);
                dp[0] += sensitivity * slope * parameters[1] / parameters[0];
                dp[1] += sensitivity * correlation;
            }
        }
    }
}
