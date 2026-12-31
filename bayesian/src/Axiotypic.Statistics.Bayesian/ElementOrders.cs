// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The order that the elements of an expression have in each list of names that it uses.</summary>
/// <remarks>
/// Group keys count as names. One search of the expression finds everything, so that comparing it several times costs
/// little. Group keys become text only if something else has element names.
/// </remarks>
internal sealed class ElementOrders
{
    private readonly List<Dimension> _dimensions = [];

    // The names in a fixed order, then the names as the expression has them. Arithmetic can combine two orders, and the
    // value is then null.
    private Dictionary<string[], string[]?>? _orders;

    /// <summary>Follows only the operations that keep each element in its place.</summary>
    internal ElementOrders(Expr expression)
    {
        var seen = new HashSet<Expr>(ReferenceEqualityComparer.Instance) { expression };
        var found = new HashSet<Dimension>(ReferenceEqualityComparer.Instance);
        var hasGroups = false;
        var next = new Stack<Expr>(seen);
        while (next.TryPop(out var node))
        {
            // Every group dimension in one expression has the same lookup, so the first stands for all of them.
            if (node.NamedDimension is { } dimension && found.Add(dimension) && (dimension.Groups is null || !hasGroups))
            {
                hasGroups |= dimension.Groups is not null;
                _dimensions.Add(dimension);
            }

            var (left, right) = node.PairedOperands;
            Visit(left);
            Visit(right);
        }

        void Visit(Expr? operand)
        {
            // One value pairs with every element, so its names say nothing about their order.
            if (operand is not null && operand.Length == expression.Length && seen.Add(operand))
            {
                next.Push(operand);
            }
        }
    }

    private bool HasNames => _dimensions.Exists(dimension => dimension.ElementNames is not null);

    /// <summary>Finds whether any part of the expression has the names of a dimension in another order.</summary>
    internal bool Reorders(Dimension dimension)
    {
        if (_dimensions.TrueForAll(own => ReferenceEquals(own, dimension)) ||
            (dimension.ElementNames is null && !HasNames) || Labels(dimension) is not { } labels)
        {
            return false;
        }

        return Orders().TryGetValue(Sort(labels), out var order) && !(order?.SequenceEqual(labels) ?? false);
    }

    /// <summary>Finds whether two expressions each have one order for the same names, and the orders differ.</summary>
    internal bool Reorders(ElementOrders other)
    {
        if (_dimensions.Count == 0 || other._dimensions.Count == 0 || (!HasNames && !other.HasNames) ||
            (_dimensions is [var own] && other._dimensions is [var only] && ReferenceEquals(own, only)))
        {
            return false;
        }

        var orders = other.Orders();
        foreach (var (names, order) in Orders())
        {
            if (order is not null && orders.TryGetValue(names, out var second) && second is not null &&
                !order.SequenceEqual(second))
            {
                return true;
            }
        }

        return false;
    }

    private Dictionary<string[], string[]?> Orders()
    {
        if (_orders is null)
        {
            _orders = new Dictionary<string[], string[]?>(NamesComparer.Instance);
            foreach (var dimension in _dimensions)
            {
                if (Labels(dimension) is not { } labels)
                {
                    continue;
                }

                var key = Sort(labels);
                if (!_orders.TryAdd(key, labels) && _orders[key] is { } order && !order.SequenceEqual(labels))
                {
                    _orders[key] = null;
                }
            }
        }

        return _orders;
    }

    // Two group keys can give the same text. The text then identifies no element.
    private static string[]? Labels(Dimension dimension)
    {
        var labels = new string[dimension.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            if (dimension.ElementLabel(i) is not { } label)
            {
                return null;
            }

            labels[i] = label;
        }

        return labels;
    }

    private static string[] Sort(string[] labels)
    {
        var sorted = labels.ToArray();
        Array.Sort(sorted, StringComparer.Ordinal);
        return sorted;
    }

    private sealed class NamesComparer : IEqualityComparer<string[]>
    {
        internal static readonly NamesComparer Instance = new();

        public bool Equals(string[]? x, string[]? y) => x.AsSpan().SequenceEqual(y);

        public int GetHashCode(string[] names)
        {
            var hash = new HashCode();
            foreach (var name in names)
            {
                hash.Add(name, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }
    }
}
