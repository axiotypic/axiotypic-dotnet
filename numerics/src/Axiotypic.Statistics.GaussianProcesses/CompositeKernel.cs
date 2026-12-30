// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

// Store operands until first use. Walk adjacent sums or products in input order without recursion
// or a copy of every prefix. Alternating operations still call one another during evaluation.
internal abstract class CompositeKernel<T> : Kernel where T : CompositeKernel<T>
{
    private readonly Kernel _left;
    private readonly Kernel _right;

    protected CompositeKernel(Kernel left, Kernel right)
        : base(Math.Max(Levels(left), Levels(right)), left.TermCount + right.TermCount, nameof(right))
    {
        _left = left;
        _right = right;
        FeatureNames = CombineNames(left, right);
        LeastColumns = Math.Max(left.LeastColumns, right.LeastColumns);
    }

    public override IReadOnlyList<string> FeatureNames { get; }

    internal override int LeastColumns { get; }

    private static int Levels(Kernel child) => child is T ? child.Depth : child.Depth + 1;

    protected IEnumerable<Kernel> Terms()
    {
        var pending = new Stack<Kernel>();
        pending.Push(this);
        while (pending.TryPop(out var kernel))
        {
            if (kernel is T pair)
            {
                pending.Push(pair._right);
                pending.Push(pair._left);
            }
            else
            {
                yield return kernel;
            }
        }
    }
}
