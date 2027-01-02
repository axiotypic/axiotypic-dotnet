// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// Shares the total mass across queries and each weighted sum across the pairs in a joint prediction.
internal readonly struct KernelMoments
{
    private readonly KernelCandidate[] _candidates;
    private readonly double[][] _means;
    private readonly double _varianceFactor;
    private readonly ExactProductSum _total;
    private readonly ExactProductSum _squaredTotal;

    internal KernelMoments(KernelCandidate[] candidates, double[][] means, double degreesOfFreedom)
    {
        _candidates = candidates;
        _means = means;
        _varianceFactor = degreesOfFreedom > 2 ? degreesOfFreedom / (degreesOfFreedom - 2) : double.PositiveInfinity;
        if (candidates.Length > 1)
        {
            // The stored masses need not add to exactly one.
            foreach (var candidate in candidates)
            {
                _total.AddProduct(candidate.PosteriorMass, 1);
            }

            _squaredTotal = _total;
            _squaredTotal.Multiply(_total);
        }
    }

    internal readonly record struct Mean(int Index, double Value, ExactProductSum WeightedSum);

    internal Mean Average(int query)
    {
        if (_candidates.Length == 1)
        {
            return new(query, _means[0][query], default);
        }

        var sum = new ExactProductSum();
        for (var i = 0; i < _candidates.Length; i++)
        {
            sum.AddProduct(_candidates[i].PosteriorMass, _means[i][query]);
        }

        return new(query, sum.GetSum(_total), sum);
    }

    // For conditional means x and y, covariance c and total mass W, the mixture covariance is
    // (W Σw(c + xy) − Σwx Σwy) / W². Rounding the means first can double the variance of two adjacent doubles.
    internal double Covariance(double[][] covariances, int entry, in Mean first, in Mean second)
    {
        var sum = new ExactProductSum();
        for (var i = 0; i < _candidates.Length; i++)
        {
            var weight = _candidates[i].PosteriorMass;
            if (weight == 0)
            {
                continue;
            }

            var term = new ExactProductSum();
            if (double.IsFinite(_varianceFactor))
            {
                term.AddProduct(_candidates[i].VarianceScale, covariances[i][entry]);
                term.Multiply(_varianceFactor);
            }
            else if (covariances[i][entry] > 0)
            {
                // At most two degrees of freedom. Only a point mass has finite marginal variance.
                return double.PositiveInfinity;
            }

            if (_candidates.Length > 1)
            {
                term.AddProduct(_means[i][first.Index], _means[i][second.Index]);
                term.Multiply(weight);
            }

            sum.Add(term);
        }

        if (_candidates.Length > 1)
        {
            sum.Multiply(_total);
            var product = first.WeightedSum;
            product.Multiply(second.WeightedSum);
            product.Multiply(-1);
            sum.Add(product);
        }

        var result = _candidates.Length > 1 ? sum.GetSum(_squaredTotal) : sum.GetSum();
        return double.IsFinite(result) ? result
            : throw new OverflowException("A predictive covariance exceeded the range of double precision.");
    }
}
