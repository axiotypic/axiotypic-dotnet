// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>A sum with a value for each row that runs as one step, such as a + b × x + u[g] + v[g] × x.</summary>
    /// <remarks>
    /// As separate steps, each lookup, product and addition writes a vector that only the next one reads, and has another
    /// vector for its derivatives. Here each term goes from its operands straight into the result. Every term has the
    /// derivative of the result, so the terms need no vectors of their own in the reverse pass either.
    /// The terms are added in the order of the expression, and each product is rounded first. The derivatives of each
    /// operand add up in the order of separate steps. So the values and the derivatives have the same bits as with those.
    /// An operand is finite. If a product or a sum on the way is not, neither is the result, so a check of the result
    /// covers them all.
    /// </remarks>
    private sealed class RowSum
    {
        private readonly BoundTerm[] _terms;

        // The function gives the place of an operand, and is told whether it has an element for each row.
        internal RowSum(RowTerm[] terms, int rows, Func<Expr?, bool, RowBlocks.Operand> locate) =>
            _terms = Array.ConvertAll(terms, term => new BoundTerm(term, locate(term.Value, term.HasValueByRow(rows)),
                locate(term.Factor, term.HasFactorByRow(rows))));

        /// <summary>Returns the terms of each sum that gains from one step, and adds the nodes that then need none.</summary>
        /// <remarks>
        /// The order lists every operand before the nodes that use it. A node joins a sum only if nothing else reads it and
        /// if it runs in the blocks of the same factor, or like the sum in none. Nodes that can be a log of zero keep
        /// their own steps, which check for overflow. So do nodes that would change the order in which the derivatives of
        /// an operand add up. A derivative could then overflow before it cancels.
        /// </remarks>
        internal static Dictionary<Expr, RowTerm[]> Find(List<Expr> order, Dictionary<Expr, Expr?> assigned,
            HashSet<Expr> active, HashSet<Expr> zeros, HashSet<Expr> joined)
        {
            var places = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
            // The places of the nodes that read each operand, from the first to the last.
            var readers = new Dictionary<Expr, List<int>>(ReferenceEqualityComparer.Instance);
            foreach (var node in order)
            {
                foreach (var operand in (ReadOnlySpan<Expr?>)[node.Left, node.Right])
                {
                    if (operand is null)
                    {
                        continue;
                    }

                    if (!readers.TryGetValue(operand, out var list))
                    {
                        readers.Add(operand, list = []);
                    }

                    list.Add(places.Count);
                }

                places.Add(node, places.Count);
            }

            var sums = new Dictionary<Expr, RowTerm[]>(ReferenceEqualityComparer.Instance);
            var separate = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
            // Start from the last addition of each sum, so that it takes in all the others.
            for (var i = order.Count - 1; i >= 0; i--)
            {
                var node = order[i];
                // A short vector does not repay the work on each term. It could also look like a value for all rows.
                if (node.Length < VectorKernels.MinimumLength || !IsSum(node) || joined.Contains(node) || zeros.Contains(node))
                {
                    continue;
                }

                var terms = new List<RowTerm>();
                var members = new List<Expr>();
                // The operands in the order in which the sum adds their derivatives, with the nodes that read them.
                var reads = new List<(Expr Operand, int Reader)>();
                do
                {
                    terms.Clear();
                    members.Clear();
                    reads.Clear();
                    Collect(node);
                }
                while (FirstOutOfTurn(i, reads) is { } early && separate.Add(order[early]));

                if (members.Count > 0)
                {
                    terms.Reverse();
                    sums.Add(node, [.. terms]);
                    joined.UnionWith(members);
                }

                void Collect(Expr last)
                {
                    while (true)
                    {
                        var (left, right) = (last.Left!, last.Right!);
                        var subtract = last.Operation == Operation.Subtract;
                        // Addition commutes exactly, so the rest of the sum can be on either side.
                        if (!subtract && !(IsSum(left) && Joins(left)) && IsSum(right) && Joins(right))
                        {
                            (left, right) = (right, left);
                        }

                        terms.Add(Read(right, subtract, last));
                        if (!IsSum(left) || !Joins(left))
                        {
                            terms.Add(Read(left, subtract: false, last));
                            return;
                        }

                        members.Add(left);
                        last = left;
                    }
                }

                bool Joins(Expr operand) => operand.Length == node.Length && readers[operand].Count == 1
                    && !zeros.Contains(operand) && !separate.Contains(operand) && InSameFactor(operand, node);

                RowTerm Read(Expr value, bool subtract, Expr sum)
                {
                    if (!Joins(value))
                    {
                        return Single(value);
                    }

                    if (value.Operation == Operation.Gather)
                    {
                        members.Add(value);
                        reads.Add((value.Left!, places[value]));
                        return new RowTerm(subtract, value.Left!, null, value);
                    }

                    if (value.Operation != Operation.Multiply)
                    {
                        return Single(value);
                    }

                    // Multiplication commutes exactly. Put a lookup first and a common factor last.
                    var (x, y) = (value.Left!, value.Right!);
                    if ((y.Operation == Operation.Gather && Joins(y)) || x.Length == 1)
                    {
                        (x, y) = (y, x);
                    }

                    if (x.Operation == Operation.Gather && Joins(x))
                    {
                        members.Add(value);
                        members.Add(x);
                        reads.Add((y, places[value]));
                        reads.Add((x.Left!, places[x]));
                        return new RowTerm(subtract, x.Left!, y, x);
                    }

                    if (subtract && y.Length != 1)
                    {
                        return Single(value);
                    }

                    members.Add(value);
                    reads.Add((x, places[value]));
                    reads.Add((y, places[value]));
                    return new RowTerm(subtract, x, y, null);

                    RowTerm Single(Expr operand)
                    {
                        reads.Add((operand, places[sum]));
                        return new RowTerm(subtract, operand, null, null);
                    }
                }
            }

            return sums;

            bool InSameFactor(Expr x, Expr y) => assigned.TryGetValue(x, out var first) == assigned.TryGetValue(y, out var second)
                && ReferenceEquals(first, second);

            // Separate steps add the derivatives of an operand from its last reader to its first. Returns a reader that the
            // sum would put before a later one. The sum and the nodes that it joins come before all earlier steps, so only
            // the readers up to the sum matter. Steps outside the factor run before or after the whole of it.
            int? FirstOutOfTurn(int sum, List<(Expr Operand, int Reader)> reads)
            {
                var previous = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
                foreach (var (operand, reader) in reads)
                {
                    if (!active.Contains(operand))
                    {
                        continue;
                    }

                    var all = readers[operand];
                    var next = all.BinarySearch(reader);
                    while (next < all.Count && (all[next] == reader || !InSameFactor(order[all[next]], order[sum])))
                    {
                        next++;
                    }

                    var before = previous.GetValueOrDefault(operand, -1);
                    if (next < all.Count && all[next] <= sum && before != all[next] && before != reader)
                    {
                        return reader;
                    }

                    previous[operand] = reader;
                }

                return null;
            }
        }

        // The derivative of x - x is zero. The step for a difference sees to that.
        private static bool IsSum(Expr node) => node.Operation == Operation.Add
            || (node.Operation == Operation.Subtract && !ReferenceEquals(node.Left, node.Right));

        /// <summary>Writes consecutive rows of the sum, starting at the given one.</summary>
        internal void Forward(int first, ReadOnlySpan<double> values, ReadOnlySpan<double> block, Span<double> output)
        {
            for (var i = 0; i < _terms.Length; i++)
            {
                ref readonly var bound = ref _terms[i];
                var value = bound.Value.Values(bound.Term.Value, first, output.Length, values, block);
                var factor = bound.Factor.Values(bound.Term.Factor, first, output.Length, values, block);
                if (i == 0)
                {
                    bound.Term.Write(first, value, factor, output);
                }
                else
                {
                    bound.Term.Add(first, value, factor, output);
                }
            }
        }

        /// <summary>Adds the derivatives of the rows that <see cref="Forward"/> wrote.</summary>
        internal void Reverse(int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> values,
            ReadOnlySpan<double> block, Span<double> derivatives, Span<double> blockDerivatives, Span<double> shared)
        {
            for (var i = _terms.Length - 1; i >= 0; i--)
            {
                ref readonly var bound = ref _terms[i];
                if (bound.Value.Active || bound.Factor.Active)
                {
                    bound.Term.AddDerivatives(first, upstream,
                        bound.Value.Values(bound.Term.Value, first, upstream.Length, values, block),
                        bound.Factor.Values(bound.Term.Factor, first, upstream.Length, values, block),
                        bound.Value.Derivatives(first, upstream.Length, derivatives, blockDerivatives, shared),
                        bound.Factor.Derivatives(first, upstream.Length, derivatives, blockDerivatives, shared));
                }
            }
        }

        private readonly record struct BoundTerm(RowTerm Term, RowBlocks.Operand Value, RowBlocks.Operand Factor);
    }

    /// <summary>One term of a sum by row: a value, perhaps looked up for each row, and perhaps times a factor.</summary>
    /// <remarks>
    /// Without a lookup the value has one element for each row or one for all of them, and so has the factor. The lookup is
    /// the node that holds the element of each row. Without a lookup, a product is subtracted only if its factor is common to
    /// all rows, and the factor then carries the sign.
    /// </remarks>
    private readonly record struct RowTerm(bool Subtract, Expr Value, Expr? Factor, Expr? Lookup)
    {
        // Multiplying by it is exact.
        private double Sign => Subtract ? -1 : 1;

        internal bool HasValueByRow(int rows) => Lookup is null && Value.Length == rows;

        internal bool HasFactorByRow(int rows) => Factor?.Length == rows;

        internal void Write(int first, ReadOnlySpan<double> value, ReadOnlySpan<double> factor, Span<double> output)
        {
            if (Lookup is not null)
            {
                var indices = Lookup.Indices.AsSpan(first, output.Length);
                for (var i = 0; i < output.Length; i++)
                {
                    output[i] = value[indices[i]];
                }

                if (!factor.IsEmpty)
                {
                    VectorKernels.Multiply(output, factor, output);
                }
            }
            else if (!factor.IsEmpty)
            {
                VectorKernels.Multiply(value, factor, output);
            }
            else if (value.Length == 1)
            {
                output.Fill(value[0]);
            }
            else
            {
                value.CopyTo(output);
            }
        }

        internal void Add(int first, ReadOnlySpan<double> value, ReadOnlySpan<double> factor, Span<double> output)
        {
            if (Lookup is not null)
            {
                if (Lookup.Runs is { } runs)
                {
                    runs.Add(value, Sign, Lookup.Indices, factor, first, output);
                }
                else
                {
                    LookupKernels.Add(value, Sign, Lookup.Indices.AsSpan(first, output.Length), factor, output);
                }
            }
            else if (!factor.IsEmpty)
            {
                VectorKernels.AccumulateProduct(output, value, factor.Length == 1 ? [Sign * factor[0]] : factor);
            }
            else if (Subtract)
            {
                VectorKernels.Subtract(output, value, output);
            }
            else
            {
                VectorKernels.Add(output, value, output);
            }
        }

        internal void AddDerivatives(int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> value,
            ReadOnlySpan<double> factor, Span<double> valueTarget, Span<double> factorTarget)
        {
            if (Lookup is not null)
            {
                // The factor comes first, as the step of the product comes before that of the lookup.
                if (!factorTarget.IsEmpty)
                {
                    LookupKernels.AccumulateFactor(factorTarget, Sign, Lookup.Indices.AsSpan(first, upstream.Length), upstream, value);
                }

                if (valueTarget.IsEmpty)
                {
                    return;
                }

                if (Lookup.Runs is { } runs)
                {
                    runs.Accumulate(valueTarget, Sign, Lookup.Indices, upstream, factor, first);
                }
                else
                {
                    LookupKernels.Accumulate(valueTarget, Sign, Lookup.Indices.AsSpan(first, upstream.Length), upstream, factor);
                }
            }
            else if (!factor.IsEmpty)
            {
                if (!valueTarget.IsEmpty)
                {
                    VectorKernels.AccumulateProduct(valueTarget, upstream, factor.Length == 1 ? [Sign * factor[0]] : factor);
                }

                if (factorTarget.Length == 1)
                {
                    VectorKernels.AccumulateSumOfProducts(factorTarget, Sign, upstream, value);
                }
                else if (!factorTarget.IsEmpty)
                {
                    VectorKernels.AccumulateProduct(factorTarget, upstream, value);
                }
            }
            else if (Subtract)
            {
                VectorKernels.AccumulateNegated(valueTarget, upstream);
            }
            else
            {
                VectorKernels.Accumulate(valueTarget, upstream);
            }
        }
    }
}
