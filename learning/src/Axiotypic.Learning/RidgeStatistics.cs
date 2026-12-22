// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// Exact sufficient statistics for a ridge fit. A new query can expose
// cancellation after training, so the model keeps the upper triangle
// until all slopes are solved exactly. No input rows are retained.
internal sealed class RidgeStatistics
{
    private readonly ExactProductSum[][] _matrix;

    internal RidgeStatistics(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets, double penalty,
        bool penalizeIntercept, RidgeColumns groups, CancellationToken cancellationToken)
    {
        Groups = groups;
        Sums = new ExactProductSum[groups.Count];
        Crosses = new ExactProductSum[groups.Count];
        SumY = ExactDotProduct.Sum(targets, cancellationToken);

        var n = targets.Length;
        var weight = groups.ConstantNormSquared;
        weight.Multiply(n);
        if (penalizeIntercept)
        {
            weight.AddProduct(penalty, 1);
        }

        Weight = weight;
        weight.Multiply(penalty);
        Regularization = weight;

        // Gather each representative once, including for strided inputs.
        // Only form the Gram matrix if the optimum has a varying effect.
        var buffer = ArrayPool<double>.Shared.Rent(checked(n * groups.Count));
        try
        {
            var constant = true;
            for (var j = 0; j < groups.Count; j++)
            {
                var column = groups.Representative(j);
                var x = buffer.AsSpan(n * j, n);
                for (var i = 0; i < n; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    x[i] = features[i, column];
                }

                Sums[j] = ExactDotProduct.Sum(x, cancellationToken);
                Shifted |= Sums[j].MagnitudeExponent != int.MinValue;
                Crosses[j] = Cross(j, ExactDotProduct.Compute(x, targets, cancellationToken), SumY);
                constant &= Crosses[j].MagnitudeExponent == int.MinValue;
            }

            if (constant)
            {
                _matrix = [];
                return;
            }

            _matrix = new ExactProductSum[groups.Count][];
            for (var i = 0; i < groups.Count; i++)
            {
                var row = _matrix[i] = new ExactProductSum[groups.Count - i];
                var x = buffer.AsSpan(n * i, n);
                for (var j = i; j < groups.Count; j++)
                {
                    var z = buffer.AsSpan(n * j, n);
                    row[j - i] = ExactDotProduct.Compute(x, z, cancellationToken);
                }
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    internal RidgeColumns Groups { get; }
    internal ExactProductSum[] Sums { get; }
    internal ExactProductSum[] Crosses { get; }
    internal ExactProductSum SumY { get; }
    internal ExactProductSum Weight { get; }
    internal ExactProductSum Regularization { get; }
    internal bool Shifted { get; }
    internal bool IsConstant => _matrix.Length == 0;

    // Keep the raw products compact until a solve actually needs them.
    internal ExactProductSum Cross(int i, int j) =>
        Cross(i, i <= j ? _matrix[i][j - i] : _matrix[j][i - j], Sums[j]);

    // Eliminate the intercept with C(x,z) = W Σxz − D (Σx)(Σz).
    private ExactProductSum Cross(int first, ExactProductSum product, ExactProductSum sum)
    {
        product.Multiply(Weight);
        sum.Multiply(Groups.ConstantNormSquared);
        sum.Multiply(Sums[first]);
        sum.Multiply(-1);
        product.Add(sum);
        return product;
    }
}
