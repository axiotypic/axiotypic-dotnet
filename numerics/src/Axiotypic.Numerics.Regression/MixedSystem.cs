// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

// Coordinates exposed to the optimizer and the model always follow the original block order.
internal abstract class MixedSystem
{
    internal abstract int Order { get; }
    internal abstract double HalfLogDeterminant { get; }
    internal abstract void Solve(ReadOnlySpan<double> right, Span<double> result);

    // Only the active group entries of the result are read by the gradient and leverage kernels.
    internal abstract void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result);
}

internal sealed class DenseMixedSystem(CholeskyFactorization factor) : MixedSystem
{
    internal override int Order => factor.Order;

    internal override double HalfLogDeterminant
    {
        get
        {
            var lower = factor.GetL();
            var value = 0.0;
            for (var j = 0; j < Order; j++)
            {
                value += Math.Log(lower[j * Order + j]);
            }

            return value;
        }
    }

    internal override void Solve(ReadOnlySpan<double> right, Span<double> result) => factor.Solve(right, result);

    internal override void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result)
    {
        result.Clear();
        for (var j = 0; j < indices.Length; j++)
        {
            result[indices[j]] = row[j];
        }

        Solve(result, result);
    }
}
