// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// For any kernel, store the query's covariances b with the training rows, the negative prediction
// weights −w and the remainder r = b − Aw. A is the covariance of the training responses y.
internal sealed class KernelProjection : QueryProjection
{
    private readonly double[] _query;
    private readonly TrainingCovariances.Table _covariances;
    private readonly ExactProductSum[] _cross;
    private readonly ExactProductSum[] _remainder;
    private readonly ExactProductSum[] _negativeWeights;

    internal KernelProjection(TrainingSystem system, in ReadOnlyTensorSpan<double> queries, int row,
        CancellationToken cancellationToken)
        : base(system, cancellationToken)
    {
        _query = new double[queries.Lengths[1]];
        for (var j = 0; j < _query.Length; j++)
        {
            _query[j] = queries[row, j];
        }

        _cross = system.Cross(queries, row, 0, cancellationToken);
        _remainder = (ExactProductSum[])_cross.Clone();
        _negativeWeights = new ExactProductSum[system.Order];
        _covariances = system.Covariances.AtLeast(0);
    }

    // Expand the covariance of the errors f(x) − wₓᵀy and f(z) − w_zᵀy.
    // Combining the last two terms gives k(x,z) − wₓᵀb_z − (bₓ − Awₓ)ᵀw_z.
    protected override ExactProductSum InnerProduct(QueryProjection other)
    {
        var second = (KernelProjection)other;
        var sum = System.Kernel.ExactCovariance(Row(_query), 0, Row(second._query), 0);
        for (var i = 0; i < _cross.Length; i++)
        {
            Token.ThrowIfCancellationRequested();
            AddProduct(ref sum, _negativeWeights[i], second._cross[i]);
            AddProduct(ref sum, _remainder[i], second._negativeWeights[i]);
        }

        return sum;

        static ReadOnlyTensorSpan<double> Row(double[] query) => new(query, [1, query.Length]);

        static void AddProduct(ref ExactProductSum sum, ExactProductSum left, in ExactProductSum right)
        {
            left.Multiply(right);
            sum.Add(left);
        }
    }

    protected override ExactProductSum[] Remainder() => _remainder;

    protected override void Apply(Correction correction)
    {
        System.Subtract(_remainder, _covariances, correction, Token);
        for (var i = 0; i < _negativeWeights.Length; i++)
        {
            var (value, exponent) = correction[i];
            _negativeWeights[i].AddProduct(-value, 1, exponent);
        }
    }
}
