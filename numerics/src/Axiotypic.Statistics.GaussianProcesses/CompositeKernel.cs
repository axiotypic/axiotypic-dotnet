// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

// Store both operands. Short expressions use the row kernels directly. Larger expressions
// keep shared operands and evaluate their instructions in order, without recursive calls.
internal abstract class CompositeKernel : Kernel
{
    // These are crossover points, not restrictions on expressions. Keep the direct path for
    // common models, including products over many columns, but bound its stack and array use.
    private const int DirectDepth = 8;
    internal const int DirectWork = 1024;

    protected CompositeKernel(Kernel left, Kernel right, bool product)
        : base(Levels(left, right, product), CombinedWork(left, right))
    {
        Left = left;
        Right = right;
        IsProduct = product;
        FeatureNames = CombineNames(left, right);
        LeastColumns = Math.Max(left.LeastColumns, right.LeastColumns);
    }

    internal Kernel Left { get; }
    internal Kernel Right { get; }
    internal bool IsProduct { get; }

    public override IReadOnlyList<string> FeatureNames { get; }

    internal override int LeastColumns { get; }

    // Count the original operands even when two affine kernels combine. Regrouping the same
    // sequence must never change the choice of arithmetic. Saturate before a count can overflow.
    internal static int CombinedWork(Kernel left, Kernel right) => (int)Math.Min(int.MaxValue, (long)left.Work + right.Work);

    internal static Kernel Create(Kernel left, Kernel right, bool product)
    {
        if (CombinedWork(left, right) > DirectWork || Levels(left, right, product) > DirectDepth)
        {
            return new PlannedKernel(left, right, product);
        }

        return product ? new ProductKernel(left, right) : new SumKernel(left, right);
    }

    private static int Levels(Kernel left, Kernel right, bool product) =>
        Math.Min(DirectDepth + 1, Math.Max(Levels(left, product), Levels(right, product)));

    private static int Levels(Kernel child, bool product) =>
        child is CompositeKernel pair && pair.IsProduct == product ? child.Depth : child.Depth + 1;

    // Adjacent sums or products form one sequence in input order.
    protected IEnumerable<Kernel> Terms()
    {
        var pending = new Stack<Kernel>();
        pending.Push(this);
        while (pending.TryPop(out var kernel))
        {
            if (kernel is CompositeKernel pair && pair.IsProduct == IsProduct)
            {
                pending.Push(pair.Right);
                pending.Push(pair.Left);
            }
            else
            {
                yield return kernel;
            }
        }
    }
}
