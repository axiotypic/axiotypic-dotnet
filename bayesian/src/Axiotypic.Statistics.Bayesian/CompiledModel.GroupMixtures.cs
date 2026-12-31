// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Finds the mixtures in the likelihood of each group, and reads the shares of their parts.</summary>
    /// <remarks>
    /// A mixture is the result of <see cref="Functions.LogAddExp"/> or <see cref="Functions.LogSumExp"/>, if the log
    /// likelihood of a row is that value plus or minus others. Its parts are the terms that the function adds up. This does
    /// not find a mixture that the model calculates in another way.
    /// </remarks>
    private sealed class GroupMixtures
    {
        private readonly Dictionary<Expr, int> _positions = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<Expr> _dependent;
        private readonly int[][] _sizes;
        private readonly Part[][] _parts;

        // The place of each mixture of a group in the workspace.
        private readonly int[][] _totals;

        internal GroupMixtures(GroupPlan plan)
        {
            foreach (var step in plan.Steps)
            {
                _positions[step.Node] = step.Start;
            }

            _dependent = new(plan.Dependent.Select(step => step.Node), ReferenceEqualityComparer.Instance);
            var groups = plan.Effects[0].Keys.Length;
            (_sizes, _parts) = (new int[groups][], new Part[groups][]);
            _totals = new int[groups][];
            var (sizes, parts, totals) = (new List<int>[groups], new List<Part>[groups], new List<int>[groups]);
            for (var g = 0; g < groups; g++)
            {
                (sizes[g], parts[g], totals[g]) = ([], [], []);
            }

            if (plan.Dependent.Any(step => ElementDependencies.IsLogSum(step.Node)))
            {
                var found = new HashSet<(int Group, int Position)>();
                for (var row = 0; row < plan.Map.Length; row++)
                {
                    var g = plan.Map[row];
                    foreach (var (sum, element) in FindSums(plan.Roots[0], row))
                    {
                        if (found.Add((g, _positions[sum] + element)))
                        {
                            var count = parts[g].Count;
                            AddParts(parts[g], sum, element, _positions[sum] + element, null);
                            sizes[g].Add(parts[g].Count - count);
                            totals[g].Add(_positions[sum] + element);
                        }
                    }
                }
            }

            for (var g = 0; g < groups; g++)
            {
                (_sizes[g], _parts[g], _totals[g]) = ([.. sizes[g]], [.. parts[g]], [.. totals[g]]);
            }

            MostParts = _parts.Max(own => own.Length);
            Most = _totals.Max(own => own.Length);
        }

        /// <summary>Gets the largest number of mixtures in one group.</summary>
        internal int Most { get; }

        /// <summary>Gets the largest number of parts in one group.</summary>
        internal int MostParts { get; }

        /// <summary>Returns the number of parts of each mixture in a group.</summary>
        internal int[] Sizes(int group) => _sizes[group];

        /// <summary>Reads the logarithm of the share that each part of a group has in its mixture.</summary>
        internal ReadOnlySpan<double> Shares(int group, ReadOnlySpan<double> workspace, Span<double> destination)
        {
            var parts = _parts[group];
            for (var p = 0; p < parts.Length; p++)
            {
                var share = 0.0;
                for (var part = parts[p]; part is not null; part = part.Outer)
                {
                    share += workspace[part.Value] - workspace[part.Total];
                }

                // If all parts are impossible, so is the whole row, and no share matters.
                destination[p] = double.IsNaN(share) ? double.NegativeInfinity : share;
            }

            return destination[..parts.Length];
        }

        /// <summary>Reads the logarithm of each mixture of a group.</summary>
        internal ReadOnlySpan<double> Totals(int group, ReadOnlySpan<double> workspace, Span<double> destination)
        {
            var totals = _totals[group];
            for (var m = 0; m < totals.Length; m++)
            {
                destination[m] = workspace[totals[m]];
            }

            return destination[..totals.Length];
        }

        // Follows additions from a value to the sums that depend on the effects.
        private IEnumerable<(Expr Sum, int Element)> FindSums(Expr node, int element)
        {
            if (!_dependent.Contains(node))
            {
                return [];
            }

            if (ElementDependencies.IsLogSum(node))
            {
                return [(node, element)];
            }

            return node.Operation switch
            {
                Operation.Add => FindSums(node.Left!, ElementOf(node.Left!)).Concat(FindSums(node.Right!, ElementOf(node.Right!))),
                Operation.Subtract => FindSums(node.Left!, ElementOf(node.Left!)),
                Operation.Gather when node.Indices![element] is >= 0 and var index => FindSums(node.Left!, index),
                Operation.Concat => element < node.Left!.Length ? FindSums(node.Left, element)
                    : FindSums(node.Right!, element - node.Left.Length),
                _ => [],
            };

            // A single value belongs to every row.
            int ElementOf(Expr operand) => operand.Length == 1 ? 0 : element;
        }

        private void AddParts(List<Part> parts, Expr sum, int element, int total, Part? outer)
        {
            if (sum.Operation == Operation.LogSumExp)
            {
                for (var i = 0; i < sum.Left!.Length; i++)
                {
                    AddPart(sum.Left, i);
                }
            }
            else
            {
                AddPart(sum.Left!, sum.Left!.Length == 1 ? 0 : element);
                AddPart(sum.Right!, sum.Right!.Length == 1 ? 0 : element);
            }

            void AddPart(Expr terms, int term)
            {
                if (ElementDependencies.IsLogSum(terms))
                {
                    // The terms of a sum in a sum are parts of the whole.
                    AddParts(parts, terms, term, total, outer);
                    return;
                }

                var part = new Part(_positions[terms] + term, total, outer);
                var inner = FindSums(terms, term).FirstOrDefault();
                if (inner.Sum is { } mixture)
                {
                    // A part can be a mixture itself, for example with a weight.
                    AddParts(parts, mixture, inner.Element, _positions[mixture] + inner.Element, part);
                    return;
                }

                parts.Add(part);
            }
        }

        // The places of a part and its total in the workspace. If the total is part of another mixture, that is the outer one.
        private sealed record Part(int Value, int Total, Part? Outer);
    }
}
