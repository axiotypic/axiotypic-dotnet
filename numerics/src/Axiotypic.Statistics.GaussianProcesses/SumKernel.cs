// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// A sum in which at least one term is not affine. Combine all constant and linear terms
// into a single affine kernel so that each pair of rows needs only one dot product.
internal sealed class SumKernel : CompositeKernel
{
    private readonly Lazy<(AffineKernel Affine, Kernel[] Others)> _terms;
    private readonly Lazy<double> _maximumCancelable;

    internal SumKernel(Kernel left, Kernel right, Size size) : base(left, right, product: false, size)
    {
        _terms = new(Flatten);
        _maximumCancelable = new(BoundCancelable);
    }

    internal override bool CanBeNegative =>
        _terms.Value.Affine.CanBeNegative || Array.Exists(_terms.Value.Others, term => term.CanBeNegative);

    internal override double Maximum => _terms.Value.Affine.Maximum + _terms.Value.Others.Sum(term => term.Maximum);

    private protected override int RowPower(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var (affine, others) = _terms.Value;
        var largest = affine.AmplificationPower(x, y);
        foreach (var term in others)
        {
            largest = Math.Max(largest, term.AmplificationPower(x, y));
        }

        // Round log2(1 + others.Length) up to account for every term, including the affine one.
        return largest + int.Log2(others.Length) + 1;
    }

    internal override double MaximumCancelable => _maximumCancelable.Value;

    // The affine term keeps its digits. The rounding errors are in the others.
    internal override double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        double sum = 0;
        foreach (var term in _terms.Value.Others)
        {
            sum += Math.Abs(term.Evaluate(x, y)) + term.Cancelable(x, y);
        }

        return sum;
    }

    private double BoundCancelable()
    {
        return CanBeNegative ? _terms.Value.Others.Sum(term => term.Maximum + term.MaximumCancelable) : 0;
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // Where a negative term does not cancel the others, the relative
        // error is about that of the least accurate term. For a squared exponential that grows
        // with the squared distance. Terms below the normal range keep the bits that they would
        // lose alone, so the number of terms does not add to the error.
        var (affine, others) = _terms.Value;
        if (!affine.TryAccumulate(x, y, out var sum, out var lost))
        {
            sum = affine.AccumulateExact(x, y, out lost);
        }

        // Retrying all the other terms after cancellation can double the work at every level.
        return TryAdd(others, x, y, sum, lost, out var result) ? result : RoundedCovariance(x, y);
    }

    internal static bool TryAdd(Kernel[] terms, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        CompensatedSum sum, double lost, out double result)
    {
        foreach (var term in terms)
        {
            var covariance = term.Evaluate(x, y);
            if (double.IsNormal(covariance))
            {
                sum.Add(covariance);
            }
            else
            {
                lost += sum.AddScaled(term.EvaluateScaled(x, y));
            }
        }

        return sum.TryGetSum(lost, out result);
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var (affine, others) = _terms.Value;
        var sum = new CompensatedSum();
        sum.Add(affine.EvaluateScaled(x, y));
        foreach (var term in others)
        {
            sum.Add(term.EvaluateScaled(x, y));
        }

        return sum.TryGetSum(0, out var result) ? result : base.EvaluateScaled(x, y);
    }

    internal override bool TryGetVariance(out ExactProductSum variance)
    {
        var (affine, others) = _terms.Value;
        if (!affine.TryGetVariance(out variance))
        {
            return false;
        }

        foreach (var term in others)
        {
            if (!term.TryGetVariance(out var addend))
            {
                return false;
            }

            variance.Add(addend);
        }

        return true;
    }

    internal override bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance)
    {
        // The rounding errors are in the terms that are not affine. Subtracting the affine term leaves their sum, and
        // changing the sign of the negative ones leaves the total of their magnitudes.
        var (affine, others) = _terms.Value;
        var magnitude = scaledCovariance - ScaledTerm(affine, x, y);
        foreach (var term in others)
        {
            if (term.CanBeNegative)
            {
                var scaled = ScaledTerm(term, x, y);
                if (term.Cancels(x, y, scaled))
                {
                    return true;
                }

                magnitude -= 2 * Math.Min(0, scaled);
            }
        }

        return magnitude > 2 * Math.Abs(scaledCovariance);

        static double ScaledTerm(Kernel term, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        {
            var covariance = term.Evaluate(x, y);
            return double.IsNormal(covariance) ? Math.ScaleB(covariance, CompensatedSum.ScaledPower)
                : term.EvaluateScaled(x, y);
        }
    }

    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var (affine, others) = _terms.Value;
        foreach (var term in others)
        {
            if (!term.IsZero(x, y))
            {
                return false;
            }
        }

        return affine.IsZero(x, y);
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        var (affine, others) = _terms.Value;
        var sum = affine.ExactCovariance(x, y);
        foreach (var term in others)
        {
            sum.Add(term.ExactCovariance(x, y, weightPower));
        }

        return sum;
    }

    // Build the list once for the evaluated sum. Repeated appends need no array copies
    // and evaluating a deeply nested sum never recurses down the expression tree.
    private (AffineKernel Affine, Kernel[] Others) Flatten()
    {
        var affine = new AffineKernel(0, 0);
        var others = FlattenTerms();
        var count = 0;
        foreach (var kernel in others)
        {
            if (kernel is AffineKernel term)
            {
                affine = affine.Combine(term);
            }
            else
            {
                others[count++] = kernel;
            }
        }

        Array.Resize(ref others, count);
        return (affine, others);
    }
}
