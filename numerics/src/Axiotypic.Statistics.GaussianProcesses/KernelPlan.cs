// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Instructions are in dependency order. A shared operand has one instruction per selection
// of input columns. Only the instruction list is shared between calls, never the row values.
internal sealed class KernelPlan
{
    private readonly record struct Step(Kernel? Leaf, int Left, int Right, bool Product, int Destination = 0);

    private readonly Step[] _steps;
    private readonly int _slots;
    private readonly int _growth;
    private readonly Kernel[]? _distances;
    private readonly bool _product;
    private readonly int _copies;
    private readonly bool _alternating;

    internal KernelPlan(CompositeKernel root)
    {
        var steps = Compile(root);
        // Check for a sum or product of distance kernels with no other operations.
        var distances = true;
        _product = root.IsProduct;
        var alternating = root.Work <= CompositeKernel.DirectWork;
        var operations = 0;
        var bounds = new (double Maximum, int Growth)[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Leaf is { } leaf)
            {
                CanBeNegative |= leaf.CanBeNegative;
                var inner = leaf is ColumnsKernel columns ? columns.Inner : leaf;
                distances &= inner is DistanceKernel;
                // Allow a factor of two per exponential for repeated use in products.
                bounds[i] = (leaf.Maximum, inner is AffineKernel affine ? affine.Growth : Kernel.BoundPower(leaf.Maximum) + 1);
            }
            else
            {
                distances &= step.Product == _product;
                operations++;
                alternating &= ChangesOperation(steps[step.Left], step) && ChangesOperation(steps[step.Right], step);
                var a = bounds[step.Left];
                var b = bounds[step.Right];
                var maximum = step.Product ? ProductMaximum(a.Maximum, b.Maximum) : a.Maximum + b.Maximum;
                bounds[i] = (maximum, Growth(a.Growth, b.Growth, step.Product));
            }
        }

        if (distances && steps.Count == 2L * root.Work - 1)
        {
            // With no shared terms the leaves appear in input order for any grouping.
            _distances = [.. steps.Select(step => step.Leaf).OfType<Kernel>()];
        }
        else if (distances && steps.Count == operations + 1 && int.IsPow2(root.Work))
        {
            // Only one distinct leaf. A saturated count (int.MaxValue) is never a power of two.
            _copies = root.Work;
        }

        // With no adjacent like operations, there is only one grouping. Counting
        // operations rules out shared subexpressions and sums folded into affine leaves.
        _alternating = alternating && !CanBeNegative && operations == root.Work - 1;
        (Maximum, _growth) = bounds[^1];
        (_steps, _slots) = AssignStorage(steps);
    }

    internal bool CanBeNegative { get; }
    internal double Maximum { get; }

    private static bool ChangesOperation(in Step child, in Step parent) =>
        child.Leaf is not null || child.Product != parent.Product;

    private static double ProductMaximum(double a, double b) =>
        a == 0 || b == 0 ? 0 : ProductKernel.MultiplyBound(a, b);

    // Bound the absolute sum with all signs made positive. Adding the exponents
    // overestimates a sum but gives the same bound for every grouping. Saturation
    // means no representable precision has reached the bound. Most calls need far less.
    internal static int Growth(int a, int b, bool product) =>
        (int)Math.Min(int.MaxValue, (long)a + b + (product ? 0 : 1));

    internal double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int scale)
    {
        if (_distances is not null && scale == 0)
        {
            double ordinary;
            if (_product
                ? ProductKernel.TryMultiply(_distances, x, y, out ordinary) && ordinary < double.MaxValue / 2
                : SumKernel.TryAdd(_distances, x, y, default, 0, out ordinary))
            {
                return ordinary;
            }
        }

        if (_copies != 0 && scale == 0 && TryRepeated(x, y, out var repeated))
        {
            return repeated;
        }

        if (TryDouble(x, y, _alternating && scale == 0, out var resultInRange))
        {
            return scale == 0 ? resultInRange : Math.ScaleB(resultInRange, scale);
        }

        using var buffer = new PooledBuffer<KernelSum>(_slots);
        // Usually two machine words of precision resolve the last bit. Cancellation or a
        // midpoint may require more. The starting precision affects only the number of passes.
        for (var bits = 128; ; bits = checked(2 * bits))
        {
            var result = Run(buffer.Values, x, y, bits, checked(DistanceKernel.BasePrecision + scale), variance: false);
            if (result.TryRound(scale, out var value))
            {
                return value;
            }
        }
    }

    private bool TryRepeated(ReadOnlySpan<double> x, ReadOnlySpan<double> y, out double result)
    {
        var leaf = _steps[0].Leaf;
        if (leaf is ColumnsKernel { Inner: DistanceKernel selected, Columns: [var column] })
        {
            return selected.TryRepeated(x[column], y[column], _copies, _product, out result);
        }

        result = 0;
        return x.Length == 1 && leaf is DistanceKernel distance &&
            distance.TryRepeated(x[0], y[0], _copies, _product, out result);
    }

    // A short alternating sequence of positive terms can use ordinary arithmetic
    // while every intermediate is normal. Otherwise accept only exact operations,
    // since even a one-bit error can change a later product or sum.
    private bool TryDouble(ReadOnlySpan<double> x, ReadOnlySpan<double> y, bool allowRounding, out double value)
    {
        value = 0;
        using var buffer = new PooledBuffer<double>(_slots);
        var values = buffer.Values;
        var same = false;
        foreach (ref readonly var step in _steps.AsSpan())
        {
            if (allowRounding)
            {
                value = step.Leaf is { } term ? term.Evaluate(x, y)
                    : step.Product ? values[step.Left] * values[step.Right] : values[step.Left] + values[step.Right];
                if (!double.IsNormal(value) || value >= double.MaxValue / 2)
                {
                    return false;
                }
            }
            else if (step.Leaf is { } leaf)
            {
                var inner = leaf is ColumnsKernel columns ? columns.Inner : leaf;
                if (inner is AffineKernel affine)
                {
                    value = affine.ExactConstant;
                }
                else
                {
                    if (!same && !x.SequenceEqual(y))
                    {
                        return false;
                    }

                    same = true;
                    value = inner.Maximum;
                }
            }
            else
            {
                var a = values[step.Left];
                var b = values[step.Right];
                if (step.Product)
                {
                    value = a * b;
                    if (a != 0 && b != 0 && !Kernel.IsExactProduct(a, b, value))
                    {
                        return false;
                    }
                }
                else
                {
                    value = a + b;
                    if (FloatingPointSummation<double>.RoundingError(a, b, value) != 0)
                    {
                        return false;
                    }
                }
            }

            if (!double.IsFinite(value))
            {
                return false;
            }

            values[step.Destination] = value;
        }

        return true;
    }

    internal ExactProductSum Expand(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int weightPower)
    {
        var fractionalBits = checked(DistanceKernel.BasePrecision + DistanceKernel.LiftPower + Math.Max(0, weightPower));
        using var buffer = new PooledBuffer<KernelSum>(_slots);
        for (var bits = fractionalBits; ; bits = checked(2 * bits))
        {
            var result = Run(buffer.Values, x, y, bits, fractionalBits, variance: false);
            if (result.TryExpand(fractionalBits, out var value))
            {
                return value;
            }
        }
    }

    internal bool TryGetVariance(out ExactProductSum variance)
    {
        // Only linear leaves have row-dependent variance. If a constant variance would
        // need rounding, let prediction compute each diagonal instead of caching it.
        variance = default;
        if (CanBeNegative)
        {
            return false;
        }

        const int Bits = DistanceKernel.BasePrecision + DistanceKernel.LiftPower;
        using var buffer = new PooledBuffer<KernelSum>(_slots);
        var result = Run(buffer.Values, default, default, Bits, 0, variance: true);
        if (result.Lower != result.Upper || result.Exponent < -Bits || result.Exponent > 1024)
        {
            return false;
        }

        return result.TryExpand(Bits, out variance);
    }

    private KernelInterval Run(Span<KernelSum> values, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int bits, int fractionalBits, bool variance)
    {
        var precision = Growth(_growth, fractionalBits, product: true);
        foreach (ref readonly var step in _steps.AsSpan())
        {
            KernelInterval result;
            if (step.Leaf is { } leaf)
            {
                if (variance)
                {
                    leaf.TryGetVariance(out var diagonal);
                    result = KernelInterval.From(diagonal);
                }
                else
                {
                    result = leaf.LeafValue(x, y, bits, precision);
                }
            }
            else
            {
                ref readonly var a = ref values[step.Left];
                ref readonly var b = ref values[step.Right];
                if (!step.Product && CanBeNegative)
                {
                    values[step.Destination] = a.Add(b, bits);
                    continue;
                }

                var left = a.Total(bits);
                var right = b.Total(bits);
                result = step.Product ? left.Multiply(right) : left.Add(right, bits);
            }

            values[step.Destination] = new KernelSum(result.Enclose(bits));
        }

        return values[_steps[^1].Destination].Total(bits);
    }

    private readonly record struct Operand(Kernel Kernel, int[]? Columns)
    {
        internal Operand Select(Kernel child)
        {
            if (child is not ColumnsKernel selection)
            {
                return new(child, Columns);
            }

            var columns = selection.Columns.ToArray();
            if (Columns is not null)
            {
                for (var i = 0; i < columns.Length; i++)
                {
                    columns[i] = Columns[columns[i]];
                }
            }

            return new(selection.Inner, columns);
        }

        public bool Equals(Operand other) =>
            Kernel == other.Kernel && Columns.AsSpan().SequenceEqual(other.Columns);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Kernel);
            foreach (var column in Columns.AsSpan())
            {
                hash.Add(column);
            }

            return hash.ToHashCode();
        }
    }

    private static List<Step> Compile(Kernel root)
    {
        var pending = new Stack<Operand>();
        var indices = new Dictionary<Operand, int>();
        var steps = new List<Step>();
        pending.Push(new(root, null));
        while (pending.TryPeek(out var operand))
        {
            Step step;
            if (operand.Kernel is CompositeKernel pair)
            {
                var left = operand.Select(pair.Left);
                if (!indices.TryGetValue(left, out var a))
                {
                    pending.Push(left);
                    continue;
                }

                var right = operand.Select(pair.Right);
                if (!indices.TryGetValue(right, out var b))
                {
                    pending.Push(right);
                    continue;
                }

                step = new(null, a, b, pair.IsProduct);
            }
            else
            {
                var leaf = operand.Columns is null ? operand.Kernel : new ColumnsKernel(operand.Kernel, operand.Columns, []);
                step = new(leaf, 0, 0, false);
            }

            indices.Add(pending.Pop(), steps.Count);
            steps.Add(step);
        }

        return steps;
    }

    // Reuse a slot immediately after its last read. A long chain needs only a few live values
    // even if its intermediate exponents grow by one bit at each multiplication.
    private static (Step[] Steps, int Slots) AssignStorage(List<Step> steps)
    {
        var last = new int[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Leaf is null)
            {
                last[step.Left] = last[step.Right] = i;
            }
        }

        var available = new Stack<int>();
        var slots = 0;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.Leaf is null)
            {
                var a = steps[step.Left].Destination;
                var b = steps[step.Right].Destination;
                if (last[step.Left] == i)
                {
                    available.Push(a);
                }

                if (step.Right != step.Left && last[step.Right] == i)
                {
                    available.Push(b);
                }

                step = step with { Left = a, Right = b };
            }

            steps[i] = step with { Destination = available.TryPop(out var slot) ? slot : slots++ };
        }

        return (steps.ToArray(), slots);
    }
}
