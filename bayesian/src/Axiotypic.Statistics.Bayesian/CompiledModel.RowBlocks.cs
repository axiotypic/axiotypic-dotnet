// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>One factor of the density that sums a term for each row, evaluated a block of rows at a time.</summary>
    /// <remarks>
    /// The factor is added straight into the density, so its own derivative is one. Each block can therefore run
    /// forward and backward in turn, while its values are still in the processor's cache. Both happen at the factor's
    /// place in the reverse pass, so derivatives of other factors arrive in the same order as without blocks.
    /// Inside the factor, the nodes that run in blocks add their derivatives before the nodes that run as a whole. If
    /// a whole node then adds far larger terms that cancel, rounding can lose the smaller derivatives.
    /// The blocks form parts. A part adds up its rows in order, and the parts are added in order. Both divisions
    /// depend only on the model, so the result has the same bits for any number of workers.
    /// </remarks>
    private sealed class RowBlocks
    {
        /// <summary>The rows in every block except the last, which can have fewer.</summary>
        internal const int BlockRows = 1024;

        /// <summary>The fewest rows that are worth a division. A shorter factor runs as whole vectors.</summary>
        internal const int MinimumRows = 4 * BlockRows;

        private const int MaximumParts = 32;

        // Several parts clear and add their own copies of the shared derivatives. Limit those copies to this many
        // values for each row, so that a model with many groups does not spend its time on them. A single part needs no
        // copy, because it adds to the derivatives of the whole graph.
        private const int SharedValuesPerRow = 4;

        // Separates the results of two parts, so that two workers do not write to one cache line.
        private const int Gap = 16;

        // The least work, in elementwise operations, that repays the cost of giving it to other threads.
        private const long MinimumSharedWork = 32 * 1024;

        private readonly int _rows;
        private readonly int _blocks;
        private readonly int _parts;
        private readonly int _sharedLength;
        private readonly bool _active;
        private readonly BlockStep[] _steps;
        private readonly (int Start, int Length, int Offset)[] _shared = [];
        // For each part, the derivatives in its copy that its rows can change.
        private readonly (int Offset, int Length)[][] _touched = [];

        // The members are the nodes that only this factor uses, one row at a time, in evaluation order. The last is
        // the operand of the sum. The positions locate every other operand in the workspace of the whole graph.
        internal RowBlocks(List<Expr> members, Dictionary<Expr, int> positions, HashSet<Expr> active, HashSet<Expr> zeros,
            Dictionary<Expr, RowTerm[]> sums)
        {
            _rows = members[^1].Length;
            _active = active.Contains(members[^1]);
            var shared = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
            // The lookups that read each shared operand, or null if anything else reads it too.
            var lookups = new Dictionary<Expr, List<int[]>?>(ReferenceEqualityComparer.Instance);
            var sharedLength = 0;
            foreach (var node in members)
            {
                if (sums.TryGetValue(node, out var terms))
                {
                    foreach (var term in terms)
                    {
                        Share(term.Value, term.HasValueByRow(_rows), term.Lookup?.Indices);
                        Share(term.Factor, term.HasFactorByRow(_rows), null);
                    }

                    continue;
                }

                Share(node.Left, node.Left is not null && ReadsRows(node, node.Left, isRight: false),
                    node.Operation == Operation.Gather ? node.Indices : null);
                Share(node.Right, node.Right is not null && ReadsRows(node, node.Right, isRight: true), null);
            }

            _blocks = ((_rows - 1) / BlockRows) + 1;
            var affordable = (long)SharedValuesPerRow * _rows / Math.Max(1, sharedLength);
            _parts = (int)Math.Clamp(affordable, 1, Math.Min(_blocks, MaximumParts));
            if (_parts > 1)
            {
                _sharedLength = sharedLength;
                _shared = [.. shared.Select(entry => (positions[entry.Key], entry.Key.Length, entry.Value))];
                _touched = [.. Enumerable.Range(0, _parts).Select(part => shared.Select(entry =>
                    Touched(part, entry.Key, entry.Value)).ToArray())];
            }

            var offsets = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
            _steps = new BlockStep[members.Count];
            var work = 0L;
            for (var i = 0; i < _steps.Length; i++)
            {
                var node = members[i];
                if (sums.TryGetValue(node, out var terms))
                {
                    _steps[i] = new BlockStep(node, i * BlockRows, default, default, new RowSum(terms, _rows, Locate), false);
                    work += terms.Length;
                }
                else
                {
                    _steps[i] = new BlockStep(node, i * BlockRows,
                        Locate(node.Left, node.Left is not null && ReadsRows(node, node.Left, isRight: false)),
                        Locate(node.Right, node.Right is not null && ReadsRows(node, node.Right, isRight: true)), null,
                        zeros.Contains(node));
                    work += Work(node);
                }

                offsets.Add(node, i * BlockRows);
            }

            RepaysWorkers = _parts > 1 && work * _rows >= MinimumSharedWork;
            WorkspaceLength = checked(BlockLength + (2 * _sharedLength));

            void Share(Expr? operand, bool byRow, int[]? indices)
            {
                if (operand is null || !active.Contains(operand) || byRow)
                {
                    return;
                }

                if (shared.TryAdd(operand, sharedLength))
                {
                    sharedLength = checked(sharedLength + operand.Length);
                    lookups.Add(operand, []);
                }

                if (indices is null)
                {
                    lookups[operand] = null;
                }

                lookups[operand]?.Add(indices!);
            }

            // In data sorted by group, a part looks up only a few neighboring groups.
            (int, int) Touched(int part, Expr operand, int offset)
            {
                if (lookups[operand] is not { } reads)
                {
                    return (offset, operand.Length);
                }

                var first = FirstBlock(part) * BlockRows;
                var end = Math.Min(_rows, FirstBlock(part + 1) * BlockRows);
                var (lowest, highest) = (int.MaxValue, 0);
                foreach (var indices in reads)
                {
                    var rows = indices.AsSpan(first, end - first);
                    lowest = Math.Min(lowest, TensorPrimitives.Min<int>(rows));
                    highest = Math.Max(highest, TensorPrimitives.Max<int>(rows));
                }

                return (offset + lowest, highest - lowest + 1);
            }

            Operand Locate(Expr? operand, bool byRow)
            {
                if (operand is null)
                {
                    return default;
                }

                var isActive = active.Contains(operand);
                if (!byRow)
                {
                    var target = !isActive ? -1 : _parts > 1 ? shared[operand] : positions[operand];
                    return new Operand(Source.Whole, positions[operand], operand.Length, target);
                }

                return operand.Operation == Operation.Constant ? new Operand(Source.Data, 0, 0, -1)
                    : offsets.TryGetValue(operand, out var offset)
                        ? new Operand(Source.Block, offset, 0, isActive ? offset : -1)
                        : new Operand(Source.Rows, positions[operand], 0, isActive ? positions[operand] : -1);
            }
        }

        /// <summary>Gets the scratch space that one worker needs for the whole factor.</summary>
        internal int WorkspaceLength { get; }

        /// <summary>Gets whether several workers can be faster than one. The choice does not change the result.</summary>
        internal bool RepaysWorkers { get; }

        private int BlockLength => 2 * BlockRows * _steps.Length;

        /// <summary>Returns the nodes that each factor evaluates in blocks, with the factor as the value.</summary>
        /// <remarks>
        /// The order lists every operand before the nodes that use it, and ends with the density. A node that is not in
        /// the result runs as a whole vector. A constant that only blocks read has the value null and never runs.
        /// </remarks>
        internal static Dictionary<Expr, Expr?> Assign(List<Expr> order)
        {
            // How the nodes seen so far use each operand: once, to add it into the density, or by row within one factor.
            // Any other use, or a mixture, has neither.
            var uses = new Dictionary<Expr, (bool Added, Expr? Factor)>(ReferenceEqualityComparer.Instance)
            {
                [order[^1]] = (true, null),
            };
            var assigned = new Dictionary<Expr, Expr?>(ReferenceEqualityComparer.Instance);
            for (var i = order.Count - 1; i >= 0; i--)
            {
                var node = order[i];
                if (!uses.TryGetValue(node, out var use))
                {
                    assigned.Add(node, null);
                }
                else if (use.Factor is { } factor && CanSplit(node))
                {
                    assigned.Add(node, factor);
                    Use(node.Left, node.Left is { } left && ReadsRows(node, left, isRight: false) ? (false, factor) : default);
                    Use(node.Right, node.Right is { } right && ReadsRows(node, right, isRight: true) ? (false, factor) : default);
                }
                else
                {
                    var next = !use.Added ? default
                        : node.Operation == Operation.Add ? (true, null)
                        : IsFactor(node) ? (false, node)
                        : default((bool, Expr?));
                    Use(node.Left, next);
                    Use(node.Right, next);
                }
            }

            return assigned;

            void Use(Expr? operand, (bool Added, Expr? Factor) next)
            {
                // A block reads a constant by row from its own data.
                if (operand is null || (operand.Operation == Operation.Constant && next.Factor is not null))
                {
                    return;
                }

                if (!uses.TryAdd(operand, next) && (next.Added || uses[operand] != next))
                {
                    uses[operand] = default;
                }
            }
        }

        /// <summary>Adds the derivatives of the factor and returns its value, with one worker.</summary>
        /// <remarks>If a row has a value that is not finite, neither is the result. The derivatives are then incomplete.</remarks>
        internal double Evaluate(ReadOnlySpan<double> values, Span<double> derivatives, Span<double> workspace)
        {
            var block = workspace[..BlockLength];
            if (_parts == 1)
            {
                return EvaluatePart(0, values, derivatives, block, derivatives);
            }

            var total = workspace.Slice(BlockLength, _sharedLength);
            var next = workspace.Slice(BlockLength + _sharedLength, _sharedLength);
            total.Clear();
            var sum = EvaluatePart(0, values, derivatives, block, total);
            for (var part = 1; part < _parts && double.IsFinite(sum); part++)
            {
                ClearTouched(part, next);
                sum += EvaluatePart(part, values, derivatives, block, next);
                AddTouched(part, next, total);
            }

            AddShared(total, derivatives);
            return sum;
        }

        /// <summary>Does the same as the other overload, with the same bits, on up to the given number of workers.</summary>
        /// <remarks>
        /// Call it only if <see cref="RepaysWorkers"/>, which needs more than one part. The workspace holds the values of
        /// the whole graph and then its derivatives, each of the given size.
        /// </remarks>
        internal double Evaluate(double[] workspace, int size, int workers)
        {
            var stride = checked(_sharedLength + 1 + Gap);
            var results = ArrayPool<double>.Shared.Rent(checked(_parts * stride));
            var used = Math.Min(workers, _parts);
            var taken = 0;
            try
            {
                // Each worker takes one part at a time. Parallel.For itself would hand out growing ranges of parts,
                // and with so few of them that leaves some workers idle.
                Parallel.For(0, used, new ParallelOptions { MaxDegreeOfParallelism = used }, _ =>
                {
                    var block = ArrayPool<double>.Shared.Rent(BlockLength);
                    try
                    {
                        for (var part = Take(); part < _parts; part = Take())
                        {
                            var shared = results.AsSpan(part * stride, _sharedLength);
                            // The first copy becomes the total.
                            if (part == 0)
                            {
                                shared.Clear();
                            }
                            else
                            {
                                ClearTouched(part, shared);
                            }

                            // Two parts write to different rows of the derivatives.
                            results[(part * stride) + _sharedLength] = EvaluatePart(part, workspace.AsSpan(0, size),
                                workspace.AsSpan(size, size), block, shared);
                        }
                    }
                    finally
                    {
                        ArrayPool<double>.Shared.Return(block);
                    }
                });

                var total = results.AsSpan(0, _sharedLength);
                var sum = results[_sharedLength];
                for (var part = 1; part < _parts; part++)
                {
                    sum += results[(part * stride) + _sharedLength];
                    AddTouched(part, results.AsSpan(part * stride, _sharedLength), total);
                }

                AddShared(total, workspace.AsSpan(size, size));
                return sum;
            }
            catch (AggregateException error) when (error.InnerExceptions.All(inner => inner is ArithmeticException))
            {
                // A check failed. Which rows the workers reached first depends on their timing, and an earlier part can have
                // a value that rejects the position instead. Let one worker decide, so that the outcome is always the same.
                return Evaluate(workspace.AsSpan(0, size), workspace.AsSpan(size, size), workspace.AsSpan(2 * size));
            }
            finally
            {
                ArrayPool<double>.Shared.Return(results);
            }

            int Take() => Interlocked.Increment(ref taken) - 1;
        }

        // The derivatives of operands that every block reads are added to the last span.
        private double EvaluatePart(int part, ReadOnlySpan<double> values, Span<double> derivatives, Span<double> block,
            Span<double> shared)
        {
            var blockValues = block[..(BlockLength / 2)];
            var blockDerivatives = block[(BlockLength / 2)..BlockLength];
            var last = _steps[^1].Offset;
            var sum = 0.0;
            var end = FirstBlock(part + 1);
            for (var i = FirstBlock(part); i < end; i++)
            {
                var first = i * BlockRows;
                var count = Math.Min(BlockRows, _rows - first);
                foreach (var step in _steps)
                {
                    var output = blockValues.Slice(step.Offset, count);
                    if (step.Sum is not null)
                    {
                        step.Sum.Forward(first, values, blockValues, output);
                    }
                    else
                    {
                        var left = step.Left.Values(step.Node.Left, first, count, values, blockValues);
                        var right = step.Right.Values(step.Node.Right, first, count, values, blockValues);
                        Step.ForwardRows(step.Node, first, left, right, output);
                        if (step.AllowsLogOfZero)
                        {
                            Step.RefuseOverflow(step.Node, left, right, output, default, 0, count);
                        }
                    }

                    if (!IsAccepted(output, step.AllowsLogOfZero))
                    {
                        return double.NaN;
                    }
                }

                sum += InterleavedSums.Sum(blockValues.Slice(last, count));

                if (!_active)
                {
                    continue;
                }

                blockDerivatives.Clear();
                blockDerivatives.Slice(last, count).Fill(1);
                for (var j = _steps.Length - 1; j >= 0; j--)
                {
                    var step = _steps[j];
                    if (step.Sum is not null)
                    {
                        step.Sum.Reverse(first, blockDerivatives.Slice(step.Offset, count), values, blockValues,
                            derivatives, blockDerivatives, shared);
                        continue;
                    }

                    if (!step.Left.Active && !step.Right.Active)
                    {
                        continue;
                    }

                    Step.ReverseRows(step.Node, first, blockDerivatives.Slice(step.Offset, count),
                        blockValues.Slice(step.Offset, count),
                        step.Left.Values(step.Node.Left, first, count, values, blockValues),
                        step.Right.Values(step.Node.Right, first, count, values, blockValues),
                        step.Left.Derivatives(first, count, derivatives, blockDerivatives, shared),
                        step.Right.Derivatives(first, count, derivatives, blockDerivatives, shared));
                }
            }

            return sum;
        }

        private int FirstBlock(int part) => (int)((long)part * _blocks / _parts);

        // Nothing reads or writes the rest of the copy.
        private void ClearTouched(int part, Span<double> copy)
        {
            foreach (var (offset, length) in _touched[part])
            {
                copy.Slice(offset, length).Clear();
            }
        }

        private void AddTouched(int part, ReadOnlySpan<double> copy, Span<double> total)
        {
            foreach (var (offset, length) in _touched[part])
            {
                VectorKernels.Accumulate(total.Slice(offset, length), copy.Slice(offset, length));
            }
        }

        private void AddShared(ReadOnlySpan<double> total, Span<double> derivatives)
        {
            foreach (var (start, length, offset) in _shared)
            {
                VectorKernels.Accumulate(derivatives.Slice(start, length), total.Slice(offset, length));
            }
        }

        // Whether each row of the node needs only the same row of the operand. A design matrix can have as many
        // columns as rows, and a group index can have as many groups, so the lengths alone do not say.
        internal static bool ReadsRows(Expr node, Expr operand, bool isRight) =>
            node.Operation is not (Operation.Dot or Operation.Gather)
            // The thresholds and gaps stay whole, even if there happen to be as many of them as rows.
            && !(isRight && node.Operation == Operation.OrderedLogistic) && operand.Length == node.Length;

        private static bool IsFactor(Expr node) => node.Operation == Operation.Sum && node.Left!.Length >= MinimumRows
            && CanSplit(node.Left);

        // Add an operation here only if ForwardRows and ReverseRows give the right result for any range of its rows.
        internal static bool CanSplit(Expr node) => node.Operation switch
        {
            Operation.Add or Operation.Subtract or Operation.Multiply or Operation.Divide or Operation.Negate => true,
            Operation.Max or Operation.Min or Operation.Sqrt or Operation.Expm1 or Operation.Log1mExp => true,
            Operation.Exp or Operation.Log or Operation.Logistic or Operation.LogLogistic or Operation.LogGamma => true,
            Operation.ScaledLogistic or Operation.PartialCorrelation or Operation.LogSechSquaredHalf => true,
            Operation.BetaShapeFromLogit or Operation.Phi or Operation.LogPhi or Operation.BinomialOfProbit => true,
            Operation.InverseCloglog or Operation.LogInverseCloglog or Operation.CloglogSurvival or Operation.BinomialOfCloglog => true,
            Operation.LogCloglogSurvival or Operation.BetaShapeFromCloglog or Operation.BetaShapeFromCloglogSurvival => true,
            Operation.BetaData or Operation.BetaBinomial or Operation.BinomialOfLogit or Operation.Poisson => true,
            Operation.NegativeBinomial or Operation.NegativeBinomialLog or Operation.OrderedLogistic => true,
            Operation.NormalPrior or Operation.NormalData => true,
            Operation.Gather or Operation.Dot or Operation.LogAddExp or Operation.PoissonRange => true,
            // The right operand joins the distribution inputs. They must all be common to every row.
            Operation.BetaLogit or Operation.GammaLog or Operation.GammaData or Operation.InverseGammaData
                or Operation.GammaScaleLog or Operation.GammaScaleData =>
                node.Right!.Length == 2,
            Operation.StudentT or Operation.HalfStudentTLog => node.Right!.Length == 3,
            // The check copies the terms, so it is worth a block only with the operation that gives them.
            Operation.LogProbability => CanSplit(node.Left!),
            // Parameters, fitted values and constants are already in memory, so a copy would gain nothing.
            _ => false,
        };

        // Approximate cost per row, relative to one elementwise addition. It decides only whether to use workers.
        private static long Work(Expr node) => node.Operation switch
        {
            Operation.Dot => node.Left!.Length,
            Operation.Exp or Operation.Log or Operation.Logistic or Operation.LogLogistic or Operation.Expm1 => 8,
            Operation.BetaShapeFromLogit or Operation.NormalPrior => 8,
            Operation.LogCloglogSurvival => 8,
            Operation.NormalData => 4,
            Operation.Log1mExp => 16,
            Operation.ScaledLogistic or Operation.BinomialOfLogit => 16,
            Operation.InverseCloglog or Operation.LogInverseCloglog or Operation.CloglogSurvival or Operation.BinomialOfCloglog => 16,
            Operation.BetaShapeFromCloglog or Operation.BetaShapeFromCloglogSurvival => 16,
            // The logarithm of the rate leaves one product and two differences.
            Operation.Poisson => node.Right is null ? 16 : 3,
            Operation.LogAddExp => 32,
            Operation.PartialCorrelation or Operation.LogSechSquaredHalf or Operation.LogGamma or Operation.BetaLogit
                or Operation.BetaProbit or Operation.BetaCloglog
                or Operation.BetaData or Operation.BetaBinomial or Operation.GammaLog or Operation.GammaData
                or Operation.InverseGammaData or Operation.GammaScaleLog or Operation.GammaScaleData
                or Operation.StudentT or Operation.HalfStudentTLog or Operation.NegativeBinomial
                or Operation.NegativeBinomialLog or Operation.PoissonRange or Operation.Phi or Operation.LogPhi
                or Operation.BinomialOfProbit or Operation.OrderedLogistic => 64,
            _ => 1,
        };

        internal enum Source
        {
            None,
            Data,
            Block,
            Rows,
            Whole,
        }

        private readonly record struct BlockStep(Expr Node, int Offset, Operand Left, Operand Right, RowSum? Sum,
            bool AllowsLogOfZero);

        // Where a block finds an operand: in the data of a constant, among the values of the block, in the same rows of a
        // whole vector, or as a whole vector that every block shares. The target is the matching place for derivatives.
        internal readonly record struct Operand(Source Source, int Offset, int Length, int Target)
        {
            internal bool Active => Source != Source.None && Target >= 0;

            internal ReadOnlySpan<double> Values(Expr? node, int first, int count, ReadOnlySpan<double> values,
                ReadOnlySpan<double> block) => Source switch
                {
                    Source.Data => node!.Data.AsSpan(first, count),
                    Source.Block => block.Slice(Offset, count),
                    Source.Rows => values.Slice(Offset + first, count),
                    Source.Whole => values.Slice(Offset, Length),
                    _ => default,
                };

            internal Span<double> Derivatives(int first, int count, Span<double> derivatives, Span<double> block,
                Span<double> shared) => !Active ? default : Source switch
                {
                    Source.Block => block.Slice(Target, count),
                    Source.Rows => derivatives.Slice(Target + first, count),
                    _ => shared.Slice(Target, Length),
                };
        }
    }
}
