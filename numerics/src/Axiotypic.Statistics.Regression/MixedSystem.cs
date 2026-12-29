// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

// Coordinates exposed to the optimizer and the model always follow the original block order.
internal abstract class MixedSystem
{
    internal abstract int Order { get; }
    internal abstract double HalfLogDeterminant { get; }
    internal abstract void Solve(ReadOnlySpan<double> right, Span<double> result);

    // Sets only the entries of the result at the given indices. The gradient and leverage kernels read no others.
    internal abstract void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result);

    // An entry of the inverse. Some row of the data must have both coordinates, because a sparse system has no others.
    internal abstract double Inverse(int i, int j);
}

internal sealed class DenseMixedSystem(CholeskyFactorization factor) : MixedSystem
{
    private double[]? _inverse;

    internal override int Order => factor.Order;

    internal override double HalfLogDeterminant
    {
        get
        {
            var value = 0.0;
            for (var j = 0; j < Order; j++)
            {
                value += Math.Log(factor.GetLDiagonal(j));
            }

            return value;
        }
    }

    internal override void Solve(ReadOnlySpan<double> right, Span<double> result) => factor.Solve(right, result);

    internal override void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result)
    {
        // The callers solve for every observation, and there are usually many more of those than coordinates.
        _inverse ??= factor.CopyInverse();
        foreach (var index in indices)
        {
            var column = _inverse.AsSpan(index * Order, Order);
            var sum = 0.0;
            for (var k = 0; k < indices.Length; k++)
            {
                sum += column[indices[k]] * row[k];
            }

            result[index] = sum;
        }
    }

    internal override double Inverse(int i, int j) => (_inverse ??= factor.CopyInverse())[i * Order + j];
}
