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

    internal readonly record struct Size(int Depth, int Work);

    protected CompositeKernel(Kernel left, Kernel right, bool product, Size size)
        : base(size.Depth, size.Work)
    {
        Left = left;
        Right = right;
        IsProduct = product;
        LeastColumns = Math.Max(left.LeastColumns, right.LeastColumns);
        var first = left.FeatureNames;
        var second = right.FeatureNames;
        FeatureNames = ReferenceEquals(first, second) ? first : CombineNames(first, second, LeastColumns);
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
        var size = new Size(Levels(left, right, product), CombinedWork(left, right));
        if (size.Work > DirectWork || size.Depth > DirectDepth)
        {
            return new PlannedKernel(left, right, product, size);
        }

        return product ? new ProductKernel(left, right, size) : new SumKernel(left, right, size);
    }

    private static int Levels(Kernel left, Kernel right, bool product) =>
        Math.Min(DirectDepth + 1, Math.Max(Levels(left, product), Levels(right, product)));

    private static int Levels(Kernel child, bool product) =>
        child is CompositeKernel pair && pair.IsProduct == product ? child.Depth : child.Depth + 1;

    // Only the direct kernels flatten their terms. Work bounds the number of terms
    // even when some are already combined or have a different operation. The output
    // grows from the front and the stack of pending operands grows from the back.
    protected Kernel[] FlattenTerms()
    {
        var terms = new Kernel[Work];
        var pending = terms.Length;
        var count = 0;
        terms[--pending] = this;
        while (pending < terms.Length)
        {
            var kernel = terms[pending++];
            if (kernel is CompositeKernel pair && pair.IsProduct == IsProduct)
            {
                terms[--pending] = pair.Right;
                terms[--pending] = pair.Left;
            }
            else
            {
                terms[count++] = kernel;
            }
        }

        Array.Resize(ref terms, count);
        return terms;
    }
}
