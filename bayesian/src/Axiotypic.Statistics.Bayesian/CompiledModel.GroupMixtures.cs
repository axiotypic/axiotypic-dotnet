// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Finds the mixtures in the likelihood of each group, and reads the shares of their parts.</summary>
    /// <remarks>
    /// <para>
    /// A mixture is the result of <see cref="Functions.LogAddExp"/> or <see cref="Functions.LogSumExp"/>, if the log
    /// likelihood of a row is that value plus or minus others. Its parts are the terms that the function adds up. This does
    /// not find a mixture that the model calculates in another way.
    /// </para>
    /// <para>
    /// A term can depend on other sums. The mixture then has a part for each way to choose one term from every sum. An
    /// integral can split by those parts, because each one is a product without a sum. But their number can double with each
    /// step of a model that goes from step to step, such as a hidden Markov model. If there are too many, each sum in the
    /// mixture is a mixture of its own that only gets checks. The share of a term is then that of all choices with this
    /// term, so the work depends on the number of sums.
    /// </para>
    /// </remarks>
    private sealed class GroupMixtures
    {
        // The most parts of a mixture with other sums in it. A mixture without them can have any number.
        private const int MaximumParts = 256;

        private readonly Dictionary<Expr, int> _positions = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<Expr> _dependent;
        private readonly Group[] _groups;

        internal GroupMixtures(GroupPlan plan)
        {
            foreach (var step in plan.Steps)
            {
                _positions[step.Node] = step.Start;
            }

            _dependent = new(plan.Dependent.Select(step => step.Node), ReferenceEqualityComparer.Instance);
            _groups = new Group[plan.Effects[0].Keys.Length];
            Array.Fill(_groups, new Group([], 0, [], [], 0, []));
            if (plan.Dependent.Any(step => ElementDependencies.IsLogSum(step.Node)))
            {
                foreach (var rows in Enumerable.Range(0, plan.Map.Length).GroupBy(row => plan.Map[row]))
                {
                    _groups[rows.Key] = Find(plan.Roots[0], rows);
                }
            }

            Length = _groups.Max(group => group.PartCount + Math.Max(group.OpenCount, group.Nodes.Length));
        }

        /// <summary>Gets the length that <see cref="Read"/> needs for the results of any group.</summary>
        internal int Length { get; }

        /// <summary>Creates the integral for a group.</summary>
        internal PlaneMixtureIntegral CreateIntegral(int group) => new(_groups[group].Sizes, _groups[group].Totals.Length);

        /// <summary>Reads the mixtures of a group.</summary>
        /// <param name="group">The group.</param>
        /// <param name="workspace">The values of the model.</param>
        /// <param name="shares">The logarithm of the share that each part has in its mixture. More values can follow.</param>
        /// <param name="logs">
        /// The logarithm of each part. For a term of a large mixture, this leaves out the sums in it. More values can follow.
        /// </param>
        internal void Read(int group, ReadOnlySpan<double> workspace, Span<double> shares, Span<double> logs)
        {
            var own = _groups[group];
            foreach (var link in own.Links)
            {
                var share = workspace[link.Value] - workspace[link.Total];
                share += link.Outer < 0 ? 0 : shares[link.Outer];

                // If all terms of a sum are impossible, so is everything that depends on it.
                shares[link.Place] = double.IsNaN(share) ? double.NegativeInfinity : share;
            }

            var part = 0;
            for (var m = 0; m < own.Totals.Length; m++)
            {
                for (var end = part + own.Sizes[m]; part < end; part++)
                {
                    logs[part] = shares[part] + workspace[own.Totals[m]];
                }
            }

            if (own.Nodes.Length == 0)
            {
                return;
            }

            // The nodes are in order, so from the end each one comes after those in it.
            var values = logs.Slice(own.PartCount, own.Nodes.Length);
            for (var n = values.Length - 1; n >= 0; n--)
            {
                var node = own.Nodes[n];
                values[n] = node.Position < 0 ? 0 : workspace[node.Position];
                for (var i = 0; node.Position < 0 && i < node.Terms.Length; i++)
                {
                    values[n] += values[node.Terms[i].Inner];
                }
            }

            // From the start, each one has its whole share before its terms divide it.
            var nodes = shares.Slice(own.PartCount, own.Nodes.Length);
            nodes.Fill(double.NegativeInfinity);
            for (var n = 0; n < nodes.Length; n++)
            {
                var node = own.Nodes[n];
                var all = node.IsFactor ? LogAdd(nodes[n], 0) : nodes[n];
                if (node.Position < 0)
                {
                    foreach (var (_, inner) in node.Terms)
                    {
                        nodes[inner] = LogAdd(nodes[inner], all);
                    }

                    continue;
                }

                foreach (var (position, inner) in node.Terms)
                {
                    var share = all + (workspace[position] - workspace[node.Position]);
                    share = double.IsNaN(share) ? double.NegativeInfinity : share;
                    (shares[part], logs[part]) = (share, workspace[position] - (inner < 0 ? 0 : values[inner]));
                    part++;
                    if (inner >= 0)
                    {
                        nodes[inner] = LogAdd(nodes[inner], share);
                    }
                }
            }
        }

        private static double LogAdd(double a, double b)
        {
            var (high, low) = a > b ? (a, b) : (b, a);
            return high - low < 40 ? high + double.LogP1(Math.Exp(low - high)) : high;
        }

        // Finds the mixtures of a group.
        private Group Find(Expr root, IEnumerable<int> rows)
        {
            var values = new List<Value>();
            var places = new Dictionary<(Expr Node, int Element), int>();
            var (sizes, totals, links) = (new List<int>(), new List<int>(), new List<Link>());
            var (partCount, openCount) = (0, 0);
            var large = new HashSet<int>();
            foreach (var factor in rows.SelectMany(row => SumsIn(new Pending(AddValue(root, row, values, places), null))))
            {
                var sum = values[factor];
                if (sum.PartCount > MaximumParts && sum.PartCount > InsideOf([factor]).Sum(inner => values[inner].Terms.Length))
                {
                    large.Add(factor);
                    continue;
                }

                var first = partCount;
                Open(sum);
                sizes.Add(partCount - first);
                totals.Add(sum.Position);
            }

            // A value is always before those that use it, so this puts it after them.
            int[] inside = [.. InsideOf(large).OrderDescending()];
            var numbers = inside.Index().ToDictionary(own => own.Item, own => own.Index);
            var nodes = Array.ConvertAll(inside, value => new Node(values[value].Position, large.Contains(value),
                Array.ConvertAll(values[value].Terms, term => (term.Position, term.Inner < 0 ? -1 : numbers[term.Inner]))));
            sizes.AddRange(nodes.Where(node => node.Position >= 0).Select(node => node.Terms.Length));
            var length = sizes.Sum();
            var placed = links.Select(link => link with { Place = PlaceOf(link), Outer = link.Outer < 0 ? -1 : PlaceOf(links[link.Outer]) });
            return new Group([.. sizes], length, [.. totals], [.. placed], openCount, nodes);

            // A term that is not a part itself has its place after all parts.
            int PlaceOf(Link link) => link.Place < 0 ? length - link.Place - 1 : link.Place;

            // The sums in a product, and in those that follow it.
            IEnumerable<int> SumsIn(Pending? pending)
            {
                while (TakeSum(ref pending) is var sum and >= 0)
                {
                    yield return sum;
                }
            }

            int TakeSum(ref Pending? pending)
            {
                while (pending is not null)
                {
                    var (value, next) = (pending.Value, pending.Next);
                    pending = next;
                    if (value >= 0 && values[value].Position >= 0)
                    {
                        return value;
                    }

                    for (var i = value < 0 ? -1 : values[value].Terms.Length - 1; i >= 0; i--)
                    {
                        pending = new Pending(values[value].Terms[i].Inner, pending);
                    }
                }

                return -1;
            }

            // The sums and products that some values depend on, with those values.
            HashSet<int> InsideOf(IEnumerable<int> outer)
            {
                var found = new HashSet<int>(outer);
                var next = new Stack<int>(found);
                while (next.TryPop(out var value))
                {
                    foreach (var (_, inner) in values[value].Terms)
                    {
                        if (inner >= 0 && found.Add(inner))
                        {
                            next.Push(inner);
                        }
                    }
                }

                return found;
            }

            // Adds a part for each way to choose one term from every sum.
            void Open(Value factor)
            {
                var next = new Stack<(int Position, int Inner, int Total, int Outer, Pending? Others)>();
                AddTerms(factor, factor.Position, -1, null);
                while (next.TryPop(out var term))
                {
                    if (term.Inner >= 0 && values[term.Inner].Position == term.Position)
                    {
                        // The term is a sum itself, so its terms are terms of the outer one.
                        AddTerms(values[term.Inner], term.Total, term.Outer, term.Others);
                        continue;
                    }

                    var others = term.Inner < 0 ? term.Others : new Pending(term.Inner, term.Others);
                    var sum = TakeSum(ref others);
                    links.Add(new Link(term.Position, term.Total, term.Outer, sum < 0 ? partCount++ : -++openCount));
                    if (sum >= 0)
                    {
                        AddTerms(values[sum], values[sum].Position, links.Count - 1, others);
                    }
                }

                // The first term is the next one.
                void AddTerms(Value sum, int total, int outer, Pending? others)
                {
                    for (var i = sum.Terms.Length - 1; i >= 0; i--)
                    {
                        next.Push((sum.Terms[i].Position, sum.Terms[i].Inner, total, outer, others));
                    }
                }
            }
        }

        // Adds a value and those that it depends on, and returns its place. That is -1 if there is no sum in it.
        private int AddValue(Expr root, int row, List<Value> values, Dictionary<(Expr Node, int Element), int> places)
        {
            var next = new Stack<(Expr Node, int Element, bool IsReady)>([(root, row, false)]);
            while (next.TryPop(out var value))
            {
                var (node, element, isReady) = value;
                if (places.ContainsKey((node, element)))
                {
                    continue;
                }

                var operands = OperandsOf(node, element);
                if (!isReady)
                {
                    next.Push((node, element, true));
                    foreach (var (operand, own) in operands)
                    {
                        next.Push((operand, own, false));
                    }

                    continue;
                }

                var isSum = operands.Length > 0 && ElementDependencies.IsLogSum(node);
                var terms = Array.ConvertAll(operands, operand => (isSum ? _positions[operand.Node] + operand.Element : -1, places[operand]));
                if (isSum)
                {
                    values.Add(new Value(_positions[node] + element, terms, terms.Sum(term => PartCountOf(term.Item2))));
                    places.Add((node, element), values.Count - 1);
                    continue;
                }

                terms = Array.FindAll(terms, term => term.Item2 >= 0);
                if (terms.Length > 1)
                {
                    values.Add(new Value(-1, terms, terms.Aggregate(1.0, (count, term) => count * PartCountOf(term.Item2))));
                }

                places.Add((node, element), terms.Length switch { 0 => -1, 1 => terms[0].Item2, _ => values.Count - 1 });
            }

            return places[(root, row)];

            double PartCountOf(int inner) => inner < 0 ? 1 : values[inner].PartCount;
        }

        // The terms of a sum, or the factors of a product, if the effects can change them.
        private (Expr Node, int Element)[] OperandsOf(Expr node, int element)
        {
            if (!_dependent.Contains(node))
            {
                return [];
            }

            return node.Operation switch
            {
                Operation.LogSumExp => [.. Enumerable.Range(0, node.Left!.Length).Select(i => (node.Left, i))],
                Operation.LogAddExp or Operation.Add => [(node.Left!, ElementOf(node.Left!)), (node.Right!, ElementOf(node.Right!))],
                Operation.Subtract => [(node.Left!, ElementOf(node.Left!))],
                Operation.Gather when node.Indices![element] is >= 0 and var index => [(node.Left!, index)],
                Operation.Concat => [element < node.Left!.Length ? (node.Left, element) : (node.Right!, element - node.Left.Length)],
                _ => [],
            };

            // A single value belongs to every row.
            int ElementOf(Expr operand) => operand.Length == 1 ? 0 : element;
        }

        // A sum, or a product of at least two values with a sum in them. A sum has a place in the workspace, and so do its
        // terms. The place is -1 for a product. Inner is the value that a term or factor depends on, or -1.
        private sealed record Value(int Position, (int Position, int Inner)[] Terms, double PartCount);

        // The values that still have to be opened.
        private sealed record Pending(int Value, Pending? Next);

        // A term of a sum, with the places of both in the workspace and that of its share. If the sum is in another term,
        // Outer is the place of the share of that one, which comes before this one.
        private readonly record struct Link(int Value, int Total, int Outer, int Place);

        // A sum or product in a large mixture. Inner is the number of the node that a term or factor depends on, or -1.
        private readonly record struct Node(int Position, bool IsFactor, (int Position, int Inner)[] Terms);

        // The mixtures that can split come first, and each of them has a total. The sums of the nodes follow. OpenCount is the
        // number of links that are not parts.
        private sealed record Group(int[] Sizes, int PartCount, int[] Totals, Link[] Links, int OpenCount, Node[] Nodes);
    }
}
