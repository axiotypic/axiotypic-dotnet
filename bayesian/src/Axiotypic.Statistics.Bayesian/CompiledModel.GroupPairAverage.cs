// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Averages the likelihood of all rows of each group over two normal effects, one draw at a time.</summary>
    /// <remarks>
    /// No row depends on two groups. One pass over the rows can therefore give every group a point of its own. A group whose
    /// average has settled needs no more points, and then the passes leave out the blocks of rows that only such groups use.
    /// <see cref="PlaneMixtureIntegral"/> chooses the points, and says what it can miss.
    /// </remarks>
    private sealed class GroupPairAverage : DrawAverage
    {
        private static readonly double s_logTwoPi = Math.Log(2 * Math.PI);

        private readonly GroupPlan _plan;
        private readonly RowSchedule _rows;
        private readonly double[] _workspace;
        private readonly GroupSpread[] _spread;
        private readonly int[] _first;
        private readonly int[] _second;
        private readonly GroupMixtures _mixtures;
        private readonly double[] _shares;
        private readonly double[] _totals;
        private readonly PlaneMixtureIntegral[] _integrals;
        private readonly bool _priorsDependOnEffects;
        private readonly double[] _values;
        private readonly int[] _active;
        private readonly int[] _activeInBlock;

        internal GroupPairAverage(GroupPlan plan, GroupSpread[] spread, RowSchedule rows, GroupMixtures mixtures)
        {
            _plan = plan;
            _spread = spread;
            _rows = rows;
            _mixtures = mixtures;
            _shares = new double[mixtures.MostParts];
            _totals = new double[mixtures.Most];
            _priorsDependOnEffects = plan.Roots.AsSpan(1).ContainsAny([.. plan.Dependent.Select(step => step.Node)]);
            _workspace = new double[plan.Size];
            _first = Array.ConvertAll(plan.Effects[0].Keys, key => plan.Offsets[0] + key);
            _second = Array.ConvertAll(plan.Effects[1].Keys, key => plan.Offsets[1] + key);
            _integrals = new PlaneMixtureIntegral[_first.Length];
            for (var g = 0; g < _integrals.Length; g++)
            {
                _integrals[g] = new PlaneMixtureIntegral(mixtures.Sizes(g));
            }

            _values = new double[_first.Length];
            _active = new int[_first.Length];
            _activeInBlock = new int[rows.BlockCount];
        }

        internal override int Average(double[] position, Span<double> result, CancellationToken token)
        {
            // The draw itself is a value that the answers of the group make plausible, so the search starts there.
            Run(_plan.Steps, position, _workspace);
            var priors = FindPriors(position);
            for (var g = 0; g < _integrals.Length; g++)
            {
                var (widthFirst, widthSecond, correlation) = _spread[g];
                _integrals[g].Start(PlaneFrame.Normal(position[_first[g]], position[_second[g]],
                    widthFirst > 0 ? widthFirst : Input(2, _plan.Effects[0].Keys[g]),
                    widthSecond > 0 ? widthSecond : Input(4, _plan.Effects[1].Keys[g]), correlation), priors[g]);
                _active[g] = g;
            }

            _rows.CountGroups(_activeInBlock);
            var active = _active.AsSpan();
            AddPriors(position, active);
            _rows.AddTerms(_workspace, _activeInBlock, _values);
            while (true)
            {
                active = TakeValues(position, active);
                if (active.IsEmpty)
                {
                    break;
                }

                token.ThrowIfCancellationRequested();
                _rows.Run(position, _workspace, _activeInBlock);
                AddPriors(position, active);
                _rows.AddTerms(_workspace, _activeInBlock, _values);
            }

            for (var g = 0; g < _integrals.Length; g++)
            {
                if (!_integrals[g].IsSettled)
                {
                    return g;
                }

                // Rounding can put the average of probabilities just above one.
                var value = _integrals[g].Value;
                result[g] = _plan.Observed.Kind == LikelihoodKind.Probability ? Math.Min(value, 0) : value;
            }

            return -1;
        }

        // Finds the joint normal prior of the two effects of each group. If the mean of one effect depends on the other, two
        // values of the other show how much.
        private PlaneFrame[] FindPriors(double[] position)
        {
            var priors = new PlaneFrame[_first.Length];
            for (var g = 0; g < priors.Length; g++)
            {
                var (first, second) = (_plan.Effects[0].Keys[g], _plan.Effects[1].Keys[g]);
                priors[g] = new PlaneFrame(Input(1, first), Input(3, second), Input(2, first), 0, 0, Input(4, second));
            }

            if (!_priorsDependOnEffects)
            {
                return priors;
            }

            // No block is active, so these passes leave out all rows.
            var means = priors.ToArray();
            var draw = position.ToArray();
            Array.Clear(_activeInBlock);
            Move(_first, g => means[g].FirstX);
            for (var g = 0; g < priors.Length; g++)
            {
                var change = Input(3, _plan.Effects[1].Keys[g]) - means[g].Y;
                priors[g] = priors[g] with
                {
                    FirstY = change,
                    Y = priors[g].Y + (change / means[g].FirstX * (means[g].X - draw[_first[g]])),
                };
            }

            Move(_first, _ => 0);
            Move(_second, g => means[g].SecondY);
            for (var g = 0; g < priors.Length; g++)
            {
                var change = Input(1, _plan.Effects[0].Keys[g]) - means[g].X;
                priors[g] = priors[g] with
                {
                    SecondX = change,
                    X = priors[g].X + (change / means[g].SecondY * (means[g].Y - draw[_second[g]])),
                };
            }

            Move(_second, _ => 0);
            return priors;

            // Moves one effect of every group away from the draw.
            void Move(int[] effect, Func<int, double> distance)
            {
                for (var g = 0; g < effect.Length; g++)
                {
                    position[effect[g]] = draw[effect[g]] + distance(g);
                }

                _rows.Run(position, _workspace, _activeInBlock);
            }
        }

        // Gives each group its value and moves it to its next point. Returns the groups that need another one.
        private Span<int> TakeValues(double[] position, Span<int> active)
        {
            var count = 0;
            foreach (var g in active)
            {
                var integral = _integrals[g];
                integral.Add(_values[g], _mixtures.Shares(g, _workspace, _shares), _mixtures.Totals(g, _workspace, _totals));
                if (integral.IsActive)
                {
                    position[_first[g]] = integral.X;
                    position[_second[g]] = integral.Y;
                    active[count++] = g;
                }
                else
                {
                    _rows.Leave(g, _activeInBlock);
                }
            }

            return active[..count];
        }

        // Starts the value of each group with the log density of both priors. The prior of one effect can depend on the
        // other effect.
        private void AddPriors(double[] position, ReadOnlySpan<int> active)
        {
            foreach (var g in active)
            {
                var (first, second) = (_plan.Effects[0].Keys[g], _plan.Effects[1].Keys[g]);
                var (scaleFirst, scaleSecond) = (Input(2, first), Input(4, second));
                var x = (position[_first[g]] - Input(1, first)) / scaleFirst;
                var y = (position[_second[g]] - Input(3, second)) / scaleSecond;
                // Halve before squaring, because a density that fits can have a square that overflows.
                _values[g] = (-0.5 * x * x) - (0.5 * y * y) - Math.Log(scaleFirst) - Math.Log(scaleSecond) - s_logTwoPi;
            }
        }

        // Reads a mean or a standard deviation, with one value for all elements or one for each.
        private double Input(int root, int element) =>
            _workspace[_plan.Results[root] + (_plan.Roots[root].Length == 1 ? 0 : element)];

        /// <summary>Returns the spread of the draws of each group, as a first guess of the shape of its peak.</summary>
        internal static GroupSpread[] Spread(Posterior source, VariableDraws[] inputs, GroupedEffect[] effects)
        {
            var (first, second) = (inputs[effects[0].Parameter], inputs[effects[1].Parameter]);
            var (keysFirst, keysSecond) = (effects[0].Keys, effects[1].Keys);
            var (valuesFirst, valuesSecond) = (new double[first.Length], new double[second.Length]);
            var sums = new (double MeanFirst, double MeanSecond, double First, double Second, double Both)[keysFirst.Length];
            var count = 0;
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    first.RestorePosition(chain, draw, valuesFirst);
                    second.RestorePosition(chain, draw, valuesSecond);
                    count++;
                    for (var g = 0; g < sums.Length; g++)
                    {
                        ref var sum = ref sums[g];
                        var x = valuesFirst[keysFirst[g]] - sum.MeanFirst;
                        var y = valuesSecond[keysSecond[g]] - sum.MeanSecond;
                        sum.MeanFirst += x / count;
                        sum.MeanSecond += y / count;
                        var rest = valuesSecond[keysSecond[g]] - sum.MeanSecond;
                        sum.First += x * (valuesFirst[keysFirst[g]] - sum.MeanFirst);
                        sum.Second += y * rest;
                        sum.Both += x * rest;
                    }
                }
            }

            return Array.ConvertAll(sums, sum =>
            {
                // Few draws can have a correlation of one. The search needs some width in every direction.
                var correlation = sum.Both / Math.Sqrt(sum.First) / Math.Sqrt(sum.Second);
                return new GroupSpread(Math.Sqrt(sum.First / count), Math.Sqrt(sum.Second / count),
                    double.IsFinite(correlation) ? Math.Clamp(correlation, -0.99, 0.99) : 0);
            });
        }
    }

    /// <summary>The standard deviations and the correlation of the two effects of a group over the draws.</summary>
    private readonly record struct GroupSpread(double First, double Second, double Correlation);

    /// <summary>Runs the steps that depend on the effects, leaving out blocks of rows that no active group uses.</summary>
    /// <remarks>
    /// A step that gives each row a value from the same row of its operands can run for any range of rows. Every other step
    /// runs as a whole, before the blocks. The blocks do not depend on which groups are active, so neither do the bits of a
    /// value.
    /// </remarks>
    private sealed class RowSchedule
    {
        // Enough rows for the vector kernels to be fast. In data that is sorted by group, a block then has few groups.
        private const int BlockRows = 128;

        private readonly GroupPlan _plan;
        private readonly Step[] _whole;
        private readonly Step[] _byRow;
        private readonly int[][] _groupsOfBlock;
        private readonly int[][] _blocksOfGroup;

        internal RowSchedule(GroupPlan plan)
        {
            _plan = plan;
            var byRow = FindByRow(plan);
            _whole = [.. plan.Dependent.Where(step => !byRow.Contains(step.Node))];
            _byRow = [.. plan.Dependent.Where(step => byRow.Contains(step.Node))];
            var map = plan.Map;
            var blocks = Enumerable.Range(0, ((map.Length - 1) / BlockRows) + 1);
            _groupsOfBlock = [.. blocks.Select(block => map.Skip(block * BlockRows).Take(BlockRows).Distinct().ToArray())];
            var blocksOfGroup = new List<int>[plan.Effects[0].Keys.Length];
            for (var g = 0; g < blocksOfGroup.Length; g++)
            {
                blocksOfGroup[g] = [];
            }

            for (var block = 0; block < _groupsOfBlock.Length; block++)
            {
                foreach (var g in _groupsOfBlock[block])
                {
                    blocksOfGroup[g].Add(block);
                }
            }

            _blocksOfGroup = Array.ConvertAll(blocksOfGroup, list => list.ToArray());
        }

        internal int BlockCount => _groupsOfBlock.Length;

        // Finds the steps that only the rows of the terms use, each from its own row.
        private static HashSet<Expr> FindByRow(GroupPlan plan)
        {
            var uses = new Dictionary<Expr, bool>(ReferenceEqualityComparer.Instance);
            var found = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
            Use(plan.Roots[0], true);
            foreach (var root in plan.Roots.AsSpan(1))
            {
                Use(root, false);
            }

            for (var i = plan.Dependent.Length - 1; i >= 0; i--)
            {
                var node = plan.Dependent[i].Node;
                var split = uses[node] && RowBlocks.CanSplit(node);
                if (split)
                {
                    found.Add(node);
                }

                Use(node.Left, split && node.Left is { } left && RowBlocks.ReadsRows(node, left, isRight: false));
                Use(node.Right, split && node.Right is { } right && RowBlocks.ReadsRows(node, right, isRight: true));
            }

            return found;

            void Use(Expr? operand, bool readsRows)
            {
                if (operand is not null)
                {
                    uses[operand] = readsRows && (!uses.TryGetValue(operand, out var before) || before);
                }
            }
        }

        /// <summary>Writes the number of groups in each block.</summary>
        internal void CountGroups(int[] activeInBlock)
        {
            for (var block = 0; block < activeInBlock.Length; block++)
            {
                activeInBlock[block] = _groupsOfBlock[block].Length;
            }
        }

        /// <summary>Takes a group out of the counts of its blocks.</summary>
        internal void Leave(int group, int[] activeInBlock)
        {
            foreach (var block in _blocksOfGroup[group])
            {
                activeInBlock[block]--;
            }
        }

        internal void Run(ReadOnlySpan<double> position, Span<double> workspace, int[] activeInBlock)
        {
            CompiledModel.Run(_whole, position, workspace);
            for (var block = 0; block < activeInBlock.Length; block++)
            {
                if (activeInBlock[block] == 0)
                {
                    continue;
                }

                var first = block * BlockRows;
                var count = Math.Min(BlockRows, _plan.Map.Length - first);
                foreach (var step in _byRow)
                {
                    var left = Operand(step.Node, step.Node.Left, step.Left, workspace, isRight: false);
                    var right = Operand(step.Node, step.Node.Right, step.Right, workspace, isRight: true);
                    Step.ForwardRows(step.Node, first, left, right, workspace.Slice(step.Start + first, count));
                    step.RefuseOverflow(Whole(step.Node.Left, step.Left, workspace), Whole(step.Node.Right, step.Right, workspace),
                        workspace.Slice(step.Start, step.Node.Length), first, count);
                }

                ReadOnlySpan<double> Operand(Expr node, Expr? operand, int start, ReadOnlySpan<double> values, bool isRight) =>
                    operand is null ? default
                    : RowBlocks.ReadsRows(node, operand, isRight) ? values.Slice(start + first, count)
                    : values.Slice(start, operand.Length);

                static ReadOnlySpan<double> Whole(Expr? operand, int start, ReadOnlySpan<double> values) =>
                    operand is null ? default : values.Slice(start, operand.Length);
            }
        }

        /// <summary>Adds the log likelihood of each row in a block with an active group to the value of its group.</summary>
        internal void AddTerms(ReadOnlySpan<double> workspace, int[] activeInBlock, double[] values)
        {
            var map = _plan.Map;
            var terms = workspace.Slice(_plan.Results[0], map.Length);
            for (var block = 0; block < activeInBlock.Length; block++)
            {
                if (activeInBlock[block] == 0)
                {
                    continue;
                }

                var end = Math.Min((block + 1) * BlockRows, map.Length);
                for (var row = block * BlockRows; row < end; row++)
                {
                    values[map[row]] += terms[row];
                }
            }
        }
    }
}
