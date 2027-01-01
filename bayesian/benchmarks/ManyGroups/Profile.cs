// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Reflection;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// Runs the same kernels as CompiledModel.Evaluate, in the same order, with a clock around each one. The steps and the row
// blocks are private, so this reads them by reflection once. Closed delegates then call the library's own code.
internal sealed class Profile
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private delegate void ForwardStep(ReadOnlySpan<double> position, Span<double> values, Span<double> output);
    private delegate void ReverseStep(ReadOnlySpan<double> values, Span<double> derivatives, Span<double> gradient);
    private delegate void ForwardRows(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output);
    private delegate void ReverseRows(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> output,
        ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> dx, Span<double> dy);
    private delegate bool Accepts(ReadOnlySpan<double> values, bool allowsLogOfZero);
    private delegate ReadOnlySpan<double> ValuesOf(Expr? node, int first, int count, ReadOnlySpan<double> values, ReadOnlySpan<double> block);
    private delegate Span<double> DerivativesOf(int first, int count, Span<double> derivatives, Span<double> block, Span<double> shared);
    private delegate void ForwardSum(int first, ReadOnlySpan<double> values, ReadOnlySpan<double> block, Span<double> output);
    private delegate void ReverseSum(int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> values, ReadOnlySpan<double> block,
        Span<double> derivatives, Span<double> blockDerivatives, Span<double> shared);
    private delegate void ClearTouched(int part, Span<double> copy);
    private delegate void AddTouched(int part, ReadOnlySpan<double> copy, Span<double> total);
    private delegate void AddShared(ReadOnlySpan<double> total, Span<double> derivatives);
    private delegate double SumOf(ReadOnlySpan<double> values);

    private sealed record Whole(Expr Node, int Start, bool Late, bool LogOfZero, ForwardStep Forward, ReverseStep Reverse, Blocks? Blocks);
    private sealed record Row(Expr Node, int Offset, bool LogOfZero, bool Active, ValuesOf Left, ValuesOf Right,
        DerivativesOf LeftTarget, DerivativesOf RightTarget, ForwardSum? SumForward, ReverseSum? SumReverse, int Clock);
    private sealed record Blocks(Row[] Rows, int Count, int BlockCount, int Parts, int SharedLength, int Clock, int CopyClock,
        ClearTouched ClearTouched, AddTouched AddTouched, AddShared AddShared);

    private static readonly Type s_step = typeof(CompiledModel).GetNestedType("Step", Hidden)!;
    private static readonly Type s_blocks = typeof(CompiledModel).GetNestedType("RowBlocks", Hidden)!;
    private static readonly ForwardRows s_forward = Static<ForwardRows>(s_step, "ForwardRows");
    private static readonly ReverseRows s_reverse = Static<ReverseRows>(s_step, "ReverseRows");
    private static readonly Accepts s_accepts = Static<Accepts>(typeof(CompiledModel), "IsAccepted");
    private static readonly SumOf s_sum = Static<SumOf>(typeof(CompiledModel).Assembly.GetReferencedAssemblies()
        .Select(Assembly.Load).Select(a => a.GetType("Axiotypic.Numerics.InterleavedSums")).First(t => t is not null)!, "Sum");
    private static readonly int s_blockRows = (int)s_blocks.GetField("BlockRows", Hidden)!.GetRawConstantValue()!;

    private readonly CompiledModel _model;
    private readonly int _size;
    private readonly int _firstLate;
    private readonly Whole[] _steps;
    private readonly List<string> _labels = [];
    private readonly long[] _forward;
    private readonly long[] _backward;
    private readonly int[] _calls;

    internal Profile(CompiledModel model)
    {
        _model = model;
        _size = Get<int>(model, "_size");
        _firstLate = Get<int>(model, "_firstLate");
        _steps = [.. Get<Array>(model, "_steps").Cast<object>().Select(Read)];
        _forward = new long[_labels.Count];
        _backward = new long[_labels.Count];
        _calls = new int[_labels.Count];
    }

    // Operations with the same label share a row: the kernel and the number of values that it reads or writes.
    internal IReadOnlyList<string> Labels => _labels;

    private Whole Read(object step)
    {
        var node = Get<Expr>(step, "Node");
        var blocks = step.GetType().GetProperty("Blocks", Hidden)!.GetValue(step);
        _labels.Add(Label(node, IsSum(step)));
        return new(node, Get<int>(step, "Start"), Get<bool>(step, "Late"), Get<bool>(step, "AllowsLogOfZero"),
            Closed<ForwardStep>(step, "Forward"), Closed<ReverseStep>(step, "Reverse"),
            blocks is null ? null : ReadBlocks(blocks));
    }

    private Blocks ReadBlocks(object blocks)
    {
        var rows = new List<Row>();
        foreach (var row in Get<Array>(blocks, "_steps"))
        {
            var node = Get<Expr>(row, "Node");
            var left = Get<object>(row, "Left");
            var right = Get<object>(row, "Right");
            var sum = IsSum(row) ? Get<object>(row, "Sum") : null;
            rows.Add(new(node, Get<int>(row, "Offset"), Get<bool>(row, "AllowsLogOfZero"),
                sum is not null || Get<bool>(left, "Active") || Get<bool>(right, "Active"),
                Closed<ValuesOf>(left, "Values"), Closed<ValuesOf>(right, "Values"),
                Closed<DerivativesOf>(left, "Derivatives"), Closed<DerivativesOf>(right, "Derivatives"),
                sum is null ? null : Closed<ForwardSum>(sum, "Forward"), sum is null ? null : Closed<ReverseSum>(sum, "Reverse"), -1));
        }

        var count = Get<int>(blocks, "_rows");
        for (var i = 0; i < rows.Count; i++)
        {
            rows[i] = rows[i] with { Clock = AddLabel(Label(rows[i].Node, rows[i].SumForward is not null)) };
        }

        return new([.. rows], count, Get<int>(blocks, "_blocks"), Get<int>(blocks, "_parts"),
            Get<int>(blocks, "_sharedLength"), AddLabel("Sum and clear a block"), AddLabel("Copies of shared derivatives"),
            Closed<ClearTouched>(blocks, "ClearTouched"), Closed<AddTouched>(blocks, "AddTouched"), Closed<AddShared>(blocks, "AddShared"));

        int AddLabel(string label)
        {
            _labels.Add(label);
            return _labels.Count - 1;
        }
    }

    // The step's own label comes first and those of its blocks follow, so walk the list in the same order.
    private int[] StepClocks()
    {
        var clocks = new int[_steps.Length];
        var next = 0;
        for (var i = 0; i < clocks.Length; i++)
        {
            clocks[i] = next++;
            next += _steps[i].Blocks is { } blocks ? blocks.Rows.Length + 2 : 0;
        }

        return clocks;
    }

    // Returns microseconds per evaluation for each label, forward and backward, less the cost of the clock.
    internal (double Forward, double Backward)[] Measure(double[] position, double[] gradient, int evaluations, out double value)
    {
        var workspace = new double[_model.WorkspaceLength];
        var clocks = StepClocks();
        Array.Clear(_forward);
        Array.Clear(_backward);
        Array.Clear(_calls);
        value = 0;
        for (var i = 0; i < evaluations; i++)
        {
            value = Evaluate(position, gradient, workspace, clocks);
        }

        var clock = ClockCost();
        var unit = 1e6 / Stopwatch.Frequency / evaluations;
        return [.. _forward.Select((ticks, i) => (Math.Max(0, ticks - (clock * _calls[i] / 2.0)) * unit,
            Math.Max(0, _backward[i] - (clock * _calls[i] / 2.0)) * unit))];
    }

    private static double ClockCost()
    {
        var best = double.PositiveInfinity;
        for (var repeat = 0; repeat < 20; repeat++)
        {
            var start = Stopwatch.GetTimestamp();
            var last = start;
            for (var i = 0; i < 1_000; i++)
            {
                last = Stopwatch.GetTimestamp();
            }

            best = Math.Min(best, (last - start) / 1_000.0);
        }

        return best;
    }

    private double Evaluate(double[] position, Span<double> gradient, double[] workspace, int[] clocks)
    {
        var values = workspace.AsSpan(0, _size);
        var derivatives = workspace.AsSpan(_size, _size);
        for (var i = 0; i < _steps.Length; i++)
        {
            if (!_steps[i].Late)
            {
                Forward(_steps[i], clocks[i], position, values);
            }
        }

        derivatives.Clear();
        derivatives[^1] = 1;
        for (var i = _steps.Length - 1; i >= 0; i--)
        {
            var step = _steps[i];
            if (step.Blocks is { } blocks)
            {
                values[step.Start] = EvaluateBlocks(blocks, values, derivatives, workspace.AsSpan(2 * _size));
                continue;
            }

            var start = Stopwatch.GetTimestamp();
            step.Reverse(values, derivatives, gradient);
            _backward[clocks[i]] += Stopwatch.GetTimestamp() - start;
            _calls[clocks[i]]++;
        }

        for (var i = _firstLate; i < _steps.Length; i++)
        {
            if (_steps[i] is { Late: true, Blocks: null } step)
            {
                Forward(step, clocks[i], position, values);
            }
        }

        return values[^1];
    }

    private void Forward(Whole step, int clock, double[] position, Span<double> values)
    {
        var start = Stopwatch.GetTimestamp();
        var output = values.Slice(step.Start, step.Node.Length);
        step.Forward(position, values, output);
        if (!s_accepts(output, step.LogOfZero))
        {
            throw new InvalidOperationException("The profile needs a position with a finite density.");
        }

        _forward[clock] += Stopwatch.GetTimestamp() - start;
        _calls[clock]++;
    }

    // Follows RowBlocks.Evaluate with one worker.
    private double EvaluateBlocks(Blocks blocks, ReadOnlySpan<double> values, Span<double> derivatives, Span<double> workspace)
    {
        var length = 2 * s_blockRows * blocks.Rows.Length;
        var block = workspace[..length];
        if (blocks.Parts == 1)
        {
            return EvaluatePart(blocks, 0, values, derivatives, block, derivatives);
        }

        var total = workspace.Slice(length, blocks.SharedLength);
        var next = workspace.Slice(length + blocks.SharedLength, blocks.SharedLength);
        var begin = Stopwatch.GetTimestamp();
        total.Clear();
        _backward[blocks.CopyClock] += Stopwatch.GetTimestamp() - begin;
        var sum = EvaluatePart(blocks, 0, values, derivatives, block, total);
        for (var part = 1; part < blocks.Parts; part++)
        {
            var start = Stopwatch.GetTimestamp();
            blocks.ClearTouched(part, next);
            _backward[blocks.CopyClock] += Stopwatch.GetTimestamp() - start;
            sum += EvaluatePart(blocks, part, values, derivatives, block, next);
            start = Stopwatch.GetTimestamp();
            blocks.AddTouched(part, next, total);
            _backward[blocks.CopyClock] += Stopwatch.GetTimestamp() - start;
        }

        var last = Stopwatch.GetTimestamp();
        blocks.AddShared(total, derivatives);
        _backward[blocks.CopyClock] += Stopwatch.GetTimestamp() - last;
        return sum;
    }

    private double EvaluatePart(Blocks blocks, int part, ReadOnlySpan<double> values, Span<double> derivatives,
        Span<double> block, Span<double> shared)
    {
        var blockValues = block[..(block.Length / 2)];
        var blockDerivatives = block[(block.Length / 2)..];
        var last = blocks.Rows[^1].Offset;
        var sum = 0.0;
        var end = (int)((long)(part + 1) * blocks.BlockCount / blocks.Parts);
        for (var i = (int)((long)part * blocks.BlockCount / blocks.Parts); i < end; i++)
        {
            var first = i * s_blockRows;
            var count = Math.Min(s_blockRows, blocks.Count - first);
            foreach (var row in blocks.Rows)
            {
                var begin = Stopwatch.GetTimestamp();
                var output = blockValues.Slice(row.Offset, count);
                if (row.SumForward is not null)
                {
                    row.SumForward(first, values, blockValues, output);
                }
                else
                {
                    s_forward(row.Node, first, row.Left(row.Node.Left, first, count, values, blockValues),
                        row.Right(row.Node.Right, first, count, values, blockValues), output);
                }

                if (!s_accepts(output, row.LogOfZero))
                {
                    throw new InvalidOperationException("The profile needs a position with a finite density.");
                }

                _forward[row.Clock] += Stopwatch.GetTimestamp() - begin;
                _calls[row.Clock]++;
            }

            var start = Stopwatch.GetTimestamp();
            sum += s_sum(blockValues.Slice(last, count));
            blockDerivatives.Clear();
            blockDerivatives.Slice(last, count).Fill(1);
            _backward[blocks.Clock] += Stopwatch.GetTimestamp() - start;
            for (var j = blocks.Rows.Length - 1; j >= 0; j--)
            {
                var row = blocks.Rows[j];
                if (!row.Active)
                {
                    continue;
                }

                var begin = Stopwatch.GetTimestamp();
                var upstream = blockDerivatives.Slice(row.Offset, count);
                if (row.SumReverse is not null)
                {
                    row.SumReverse(first, upstream, values, blockValues, derivatives, blockDerivatives, shared);
                }
                else
                {
                    s_reverse(row.Node, first, upstream, blockValues.Slice(row.Offset, count),
                        row.Left(row.Node.Left, first, count, values, blockValues),
                        row.Right(row.Node.Right, first, count, values, blockValues),
                        row.LeftTarget(first, count, derivatives, blockDerivatives, shared),
                        row.RightTarget(first, count, derivatives, blockDerivatives, shared));
                }

                _backward[row.Clock] += Stopwatch.GetTimestamp() - begin;
                _calls[row.Clock]++;
            }
        }

        return sum;
    }

    private static bool IsSum(object step) => step.GetType().GetProperty("Sum", Hidden)!.GetValue(step) is not null;

    private static string Label(Expr node, bool isSum) => node.Operation switch
    {
        _ when isSum => "Sum by row, with its lookups and products",
        Operation.Dot => $"Dot, {node.Left!.Length} columns",
        Operation.Gather when node.Length > 1 => "Gather (look up by group)",
        _ => node.Operation.ToString(),
    };

    private static T Get<T>(object owner, string name)
    {
        var type = owner.GetType();
        return (T)(type.GetField(name, Hidden)?.GetValue(owner) ?? type.GetProperty(name, Hidden)!.GetValue(owner))!;
    }

    private static T Closed<T>(object owner, string method) where T : Delegate =>
        (T)Delegate.CreateDelegate(typeof(T), owner, owner.GetType().GetMethod(method, Hidden, typeof(T).GetMethod("Invoke")!
            .GetParameters().Select(p => p.ParameterType).ToArray())!);

    private static T Static<T>(Type owner, string method) where T : Delegate =>
        owner.GetMethod(method, Hidden, typeof(T).GetMethod("Invoke")!.GetParameters().Select(p => p.ParameterType).ToArray())!
            .CreateDelegate<T>();
}
