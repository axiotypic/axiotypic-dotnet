// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>Checks the expression that a caller's density function returns.</summary>
internal static class DensityGraph
{
    /// <summary>Returns whether two graphs calculate the same thing in the same way from the same parameters.</summary>
    internal static bool Same(Expr? first, Expr? second)
    {
        var seen = new HashSet<(Expr, Expr)>();
        var next = new Stack<(Expr?, Expr?)>([(first, second)]);
        while (next.TryPop(out var pair))
        {
            var (a, b) = pair;
            if (ReferenceEquals(a, b))
            {
                continue;
            }

            if (a is null || b is null || IsLeaf(a) || a.Operation != b.Operation || a.Length != b.Length
                || !ReferenceEquals(a.Process, b.Process) || !a.Data.AsSpan().SequenceEqual(b.Data)
                || !a.Indices.AsSpan().SequenceEqual(b.Indices))
            {
                return false;
            }

            if (seen.Add((a, b)))
            {
                next.Push((a.Left, b.Left));
                next.Push((a.Right, b.Right));
            }
        }

        return true;
    }

    /// <summary>Returns whether every parameter behind an expression is also behind the values or an input.</summary>
    /// <remarks>
    /// This compares the parameters and not the inputs themselves, because the logarithm of an exponential is the operand
    /// of the exponential, which is not an input.
    /// </remarks>
    internal static bool UsesOnly(Expr expression, Expr? values, Expr[] inputs)
    {
        var allowed = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        foreach (var root in inputs)
        {
            allowed.UnionWith(Nodes(root).Where(IsLeaf));
        }

        if (values is not null)
        {
            allowed.UnionWith(Nodes(values).Where(IsLeaf));
        }

        return Nodes(expression).Where(IsLeaf).All(allowed.Contains);
    }

    /// <summary>Returns whether a result for one element can depend on the value of another.</summary>
    internal static bool MixesElements(Expr terms, Expr values)
    {
        // The logarithm of an exponential is its operand, so a function can also reach the coordinate behind the values.
        var depends = new HashSet<Expr>(ReferenceEqualityComparer.Instance) { values };
        if (values.Operation is Operation.Exp or Operation.Logistic)
        {
            depends.Add(values.Left!);
        }

        // Operands come before the nodes that use them.
        foreach (var node in CompiledModel.Order([terms]))
        {
            if (depends.Contains(node) || !(Depends(node.Left) || Depends(node.Right)))
            {
                continue;
            }

            if (!Expr.IsElementwise(node.Operation))
            {
                return true;
            }

            depends.Add(node);
        }

        return false;

        bool Depends(Expr? operand) => operand is not null && depends.Contains(operand);
    }

    private static bool IsLeaf(Expr node) =>
        node.Operation is Operation.Parameter or Operation.Fitted or Operation.PredictiveNormal;

    private static List<Expr> Nodes(Expr root) => CompiledModel.Order([root]);
}
