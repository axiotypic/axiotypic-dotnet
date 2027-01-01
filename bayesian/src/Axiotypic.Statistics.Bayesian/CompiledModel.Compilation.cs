// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    // Lists every operand before the nodes that use it. A node to skip is left out, with any operands that only it uses.
    internal static List<Expr> Order(Expr[] roots, List<Expr>? skip = null)
    {
        // Iterative postorder avoids consuming the call stack for a long sum of likelihoods.
        var order = new List<Expr>();
        var visited = new HashSet<Expr>(skip ?? [], ReferenceEqualityComparer.Instance);
        var stack = new Stack<Expr>();
        foreach (var root in roots)
        {
            stack.Push(root);
        }

        while (stack.TryPeek(out var node))
        {
            if (visited.Contains(node))
            {
                stack.Pop();
            }
            else if (node.Left is { } left && !visited.Contains(left))
            {
                stack.Push(left);
            }
            else if (node.Right is { } right && !visited.Contains(right))
            {
                stack.Push(right);
            }
            else
            {
                stack.Pop();
                visited.Add(node);
                order.Add(node);
            }
        }

        return order;
    }

    internal static InvalidOperationException UnusedParameter() =>
        new("Every declared parameter must contribute to the log density.");

    // A flat coordinate omitted by every gather has infinite mass, even if it occurs in a named output.
    // Walk the density from its root, since row blocks can hide gathers from the list of evaluation steps.
    internal void CheckFreeVectors()
    {
        if (_freeVectors is null)
        {
            return;
        }

        // Any other use might read the whole vector. Exclude those vectors before allocating per-element flags,
        // even when a gather comes first in the density.
        var order = Order([_steps[^1].Node]);
        var used = _freeVectors.ToDictionary(block => block.Offset, _ => Array.Empty<bool>());
        foreach (var node in order)
        {
            if (node.Operation != Operation.Gather && node.Left is { Operation: Operation.Parameter } left)
            {
                used.Remove(left.Offset);
            }

            if (node.Right is { Operation: Operation.Parameter } right)
            {
                used.Remove(right.Offset);
            }

            if (used.Count == 0)
            {
                return;
            }
        }

        foreach (var node in order)
        {
            if (node is { Operation: Operation.Gather, Left: { Operation: Operation.Parameter } source }
                && used.TryGetValue(source.Offset, out var seen))
            {
                if (seen.Length == 0)
                {
                    used[source.Offset] = seen = new bool[source.Length];
                }

                foreach (var index in node.Indices!)
                {
                    seen[index] = true;
                }
            }
        }

        foreach (var block in _freeVectors)
        {
            if (used.TryGetValue(block.Offset, out var seen))
            {
                var index = Array.IndexOf(seen, false);
                if (index >= 0)
                {
                    throw new InvalidOperationException(
                        $"The log density leaves '{block.Name}[{index}]' unused. Give it a prior or remove it.");
                }
            }
        }
    }

    // Finds the nodes that can be minus infinity, the log of zero, without rejecting the position. Every use of such a
    // node ends in a log-sum, which gives it no weight and so a derivative of exactly zero. The operations are the ones
    // whose reverse pass keeps that zero. The order lists every operand before the nodes that use it.
    private static HashSet<Expr> LogsOfZero(List<Expr> order, Expr[] roots)
    {
        var allowed = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        if (!order.Exists(ElementDependencies.IsLogSum))
        {
            return allowed;
        }

        var refused = new HashSet<Expr>(roots, ReferenceEqualityComparer.Instance);
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            var isLogSum = ElementDependencies.IsLogSum(node);
            var passesOn = node.Operation is Operation.Add or Operation.Subtract or Operation.Sum or Operation.Gather
                or Operation.Concat or Operation.LogProbability;
            if (!refused.Contains(node) && (isLogSum || passesOn || GivesLogOfZero(node)))
            {
                allowed.Add(node);
            }

            if (isLogSum || (passesOn && allowed.Contains(node)))
            {
                // Subtracting minus infinity gives plus infinity or NaN, which IsAccepted refuses.
                continue;
            }

            foreach (var operand in (ReadOnlySpan<Expr?>)[node.Left, node.Right])
            {
                if (operand is not null)
                {
                    refused.Add(operand);
                }
            }
        }

        return allowed;
    }

    // Whether finite operands can give minus infinity as the log of a probability of zero, and not from an overflow.
    private static bool GivesLogOfZero(Expr node) =>
        node.Operation is Operation.Log or Operation.Log1mExp or Operation.Binomial or Operation.BinomialOfLog
            or Operation.NegativeBinomial or Operation.Multinomial
        // A count with a finite logarithm of its rate is possible, so there minus infinity is an overflow.
        || node is { Operation: Operation.Poisson or Operation.PoissonRange, Right: null };

    // Returns the values of an expression that depends on no parameter.
    internal static double[] EvaluateConstant(Expr value)
    {
        var plan = CompileSteps([value], out var size, out _, out var offsets);
        var workspace = new double[size];
        Run(plan, [], workspace);
        return workspace.AsSpan(offsets[0], value.Length).ToArray();
    }

    // Blocks keep no values for the nodes inside them, so a caller that reads those values must not use blocks. Only
    // the density uses them.
    private static Step[] CompileSteps(Expr[] roots, out int size, out int connected, out int[] offsets,
        bool useBlocks = false)
    {
        roots = Array.ConvertAll(roots, root => root.Unnamed);
        var order = Order(roots);
        var assigned = useBlocks ? RowBlocks.Assign(order) : [];
        var members = new Dictionary<Expr, List<Expr>>(ReferenceEqualityComparer.Instance);
        var positions = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        // Only nodes that depend on a parameter need derivatives in the reverse pass.
        var active = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        foreach (var node in order)
        {
            if (node.Operation == Operation.Parameter || (node.Left is not null && active.Contains(node.Left))
                || (node.Right is not null && active.Contains(node.Right)))
            {
                active.Add(node);
            }
        }

        var late = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var zeros = LogsOfZero(order, roots);
        // A log-sum ignores minus infinity, so an overflow in anything that it depends on could go unseen. The density
        // rejects any other infinity, so there only the steps that can keep one need the check.
        var inputs = useBlocks ? [] : ElementDependencies.LogSumInputs(order, roots);
        // Nor do the sums by row keep values for the nodes that they join.
        var joined = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var sums = useBlocks ? RowSum.Find(order, assigned, active, zeros, joined) : [];
        var steps = new List<Step>();
        size = 0;
        connected = 0;
        foreach (var node in order)
        {
            if (joined.Contains(node))
            {
                continue;
            }

            if (assigned.TryGetValue(node, out var factor))
            {
                if (factor is not null)
                {
                    if (!members.TryGetValue(factor, out var list))
                    {
                        members.Add(factor, list = []);
                    }

                    list.Add(node);
                }

                continue;
            }

            var blocks = members.TryGetValue(node, out var rows) ? new RowBlocks(rows, positions, active, zeros, sums) : null;
            var sum = sums.TryGetValue(node, out var terms) ? new RowSum(terms, node.Length, Locate) : null;
            var left = node.Left is null || blocks is not null || sum is not null ? 0 : positions[node.Left];
            var right = node.Right is null || sum is not null ? 0 : positions[node.Right];

            var isLate = blocks is not null || (node.Left is not null && late.Contains(node.Left))
                || (node.Right is not null && late.Contains(node.Right));
            if (isLate)
            {
                late.Add(node);
            }

            // Place factor scratch before the result so the root remains the last value.
            size = checked(size + (node.Process?.WorkspaceLength ?? node.Multivariate?.WorkspaceLength ??
                node.Weights?.WorkspaceLength ?? node.Function?.WorkspaceLength ?? 0));
            var leftActive = node.Left is not null && active.Contains(node.Left);
            var rightActive = node.Right is not null && active.Contains(node.Right);
            var activeInputs = node.Function is { } function ? Array.ConvertAll(function.Inputs, active.Contains) : null;
            steps.Add(new Step(node, size, left, right, leftActive, rightActive, activeInputs, blocks, sum, isLate,
                zeros.Contains(node), inputs.GetValueOrDefault(node)));
            positions.Add(node, size);
            size = checked(size + node.Length);
            if (node.Operation == Operation.Parameter)
            {
                connected += node.Length;
            }
        }

        offsets = roots.Select(root => positions[root]).ToArray();
        return [.. steps];

        // Without blocks every operand is a whole vector.
        RowBlocks.Operand Locate(Expr? operand, bool byRow) => operand is null ? default
            : new(RowBlocks.Source.Whole, positions[operand], operand.Length, active.Contains(operand) ? positions[operand] : -1);
    }
}
