// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// For k(x,z) = linear variance × xᵀz + constant variance, f is a linear combination of the features
// plus an optional intercept. Express the prediction error f(x) − wᵀy in terms of the independent random
// slopes, intercept and training errors. Store the coefficient of each of these variables. The covariance
// of two prediction errors is the dot product of their coefficients weighted by the corresponding variances.
// This avoids rounding the square roots of the variances.
internal sealed class AffineProjection : QueryProjection
{
    private readonly ExactProductSum _linearVariance;
    private readonly ExactProductSum _constantVariance;
    private readonly int _width;
    private readonly ExactProductSum[] _coordinates;

    internal AffineProjection(TrainingSystem system, in ExactProductSum linearVariance,
        in ExactProductSum constantVariance, in ReadOnlyTensorSpan<double> queries, int row,
        CancellationToken cancellationToken)
        : base(system, cancellationToken)
    {
        _linearVariance = linearVariance;
        _constantVariance = constantVariance;
        _width = (int)queries.Lengths[1];
        _coordinates = new ExactProductSum[checked(_width + 1 + (system.NoiseVariance == 0 ? 0 : system.Order))];
        for (var j = 0; j < _width; j++)
        {
            _coordinates[j].AddProduct(queries[row, j], 1);
        }

        if (constantVariance.Sign != 0)
        {
            _coordinates[_width].AddProduct(1, 1);
        }
    }

    protected override ExactProductSum InnerProduct(QueryProjection other)
    {
        ReadOnlySpan<ExactProductSum> a = _coordinates;
        ReadOnlySpan<ExactProductSum> b = ((AffineProjection)other)._coordinates;
        var sum = Dot(a[.._width], b[.._width]);
        sum.Multiply(_linearVariance);
        var intercept = Dot(a.Slice(_width, 1), b.Slice(_width, 1));
        intercept.Multiply(_constantVariance);
        sum.Add(intercept);
        var noise = Dot(a[(_width + 1)..], b[(_width + 1)..]);
        noise.Multiply(System.NoiseVariance);
        sum.Add(noise);
        return sum;

        static ExactProductSum Dot(ReadOnlySpan<ExactProductSum> a, ReadOnlySpan<ExactProductSum> b)
        {
            var sum = new ExactProductSum();
            for (var j = 0; j < a.Length; j++)
            {
                var term = a[j];
                term.Multiply(b[j]);
                sum.Add(term);
            }

            return sum;
        }
    }

    // The covariances of the remaining coordinates with each training row.
    protected override ExactProductSum[] Remainder()
    {
        var intercept = _coordinates[_width];
        intercept.Multiply(_constantVariance);
        var remainder = new ExactProductSum[System.Order];
        for (var i = 0; i < remainder.Length; i++)
        {
            Token.ThrowIfCancellationRequested();
            var training = System.Row(i);
            var sum = new ExactProductSum();
            for (var j = 0; j < training.Length; j++)
            {
                var term = _coordinates[j];
                term.Multiply(training[j]);
                sum.Add(term);
            }

            sum.Multiply(_linearVariance);
            sum.Add(intercept);
            if (System.NoiseVariance != 0)
            {
                var noise = _coordinates[_width + 1 + i];
                noise.Multiply(System.NoiseVariance);
                sum.Add(noise);
            }

            remainder[i] = sum;
        }

        return remainder;
    }

    protected override void Apply(Correction correction)
    {
        // Subtract exact multiples of whole rows. Rounding a coordinate could add a component that is orthogonal to every
        // training row, which no later correction could remove.
        for (var i = 0; i < System.Order; i++)
        {
            Token.ThrowIfCancellationRequested();
            var training = System.Row(i);
            var (value, exponent) = correction[i];
            for (var j = 0; j < training.Length; j++)
            {
                _coordinates[j].AddProduct(-value, training[j], exponent);
            }

            if (_constantVariance.Sign != 0)
            {
                _coordinates[_width].AddProduct(-value, 1, exponent);
            }

            if (System.NoiseVariance != 0)
            {
                _coordinates[_width + 1 + i].AddProduct(-value, 1, exponent);
            }
        }
    }
}
