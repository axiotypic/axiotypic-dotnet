// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.GaussianProcesses;

// A sum in which at least one term is not affine.
internal sealed class SumKernel : Kernel
{
    private readonly Kernel _left;
    private readonly Kernel _right;
    private readonly Lazy<(AffineKernel Affine, Kernel[] Others)> _terms;

    internal SumKernel(Kernel left, Kernel right)
    {
        _left = left;
        _right = right;
        _terms = new(Flatten);
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // Only the affine term can be negative. Where it does not cancel the others, the relative
        // error is about that of the least accurate term. For a squared exponential that grows
        // with the squared distance. A term that rounds to zero loses at most 2^-1075.
        var (affine, others) = _terms.Value;
        var sum = new CompensatedSum(affine.Evaluate(x, y));
        foreach (var term in others)
        {
            sum.Add(term.Evaluate(x, y));
        }

        return sum.TryGetSum(out var result) ? result : RoundedCovariance(x, y);
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int exponent)
    {
        var (affine, others) = _terms.Value;
        var sum = new CompensatedSum(affine.EvaluateScaled(x, y, exponent));
        foreach (var term in others)
        {
            sum.Add(term.EvaluateScaled(x, y, exponent));
        }

        return sum.TryGetSum(out var result) ? result : base.EvaluateScaled(x, y, exponent);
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
        var others = new List<Kernel>();
        var pending = new Stack<Kernel>();
        pending.Push(this);
        while (pending.TryPop(out var kernel))
        {
            if (kernel is SumKernel sum)
            {
                pending.Push(sum._right);
                pending.Push(sum._left);
            }
            else if (kernel is AffineKernel term)
            {
                affine = affine.Combine(term);
            }
            else
            {
                others.Add(kernel);
            }
        }

        return (affine, others.ToArray());
    }
}
