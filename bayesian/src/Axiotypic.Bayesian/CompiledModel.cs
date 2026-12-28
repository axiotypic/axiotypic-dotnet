// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Bayesian.Sampling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>An immutable evaluation order for a scalar log density and its reverse-mode gradient.</summary>
/// <remarks>
/// The forward pass retains each intermediate value. The backward pass adds all downstream contributions
/// before visiting a shared operand. See Baydin et al., Automatic Differentiation in Machine Learning
/// (2018), section 3.2, https://jmlr.org/papers/v18/17-468.html.
/// A sum over many rows runs a block of rows at a time. The blocks depend only on the model.
/// </remarks>
public sealed partial class CompiledModel : IDiagnosedLogDensity
{
    private readonly Step[] _steps;
    private readonly List<ModelParameter>? _freeVectors;
    private readonly int _firstLate;
    private readonly int _size;

    private readonly Step[] _outputSteps;
    private readonly int[] _outputOffsets;

    // Fitted inputs occupy fixed slots interleaved with new coordinates. Some inputs
    // are needed only for prediction, and a prediction-only batch may have no density.
    internal CompiledModel(UpdatePlan plan)
        : this(plan.Target ?? Expr.Constant(0), plan.CoordinateCount, plan.Parameters, plan.Outputs, null,
            plan.Outcomes, [], plan.DensityId)
    { }

    internal CompiledModel(Expr root, int coordinateCount, ModelParameter[] parameters, NamedOutput[] outputs,
        ParameterPrior[]? priors, OutcomeSpec[] outcomes, ObservedFactor[] observations, object densityId,
        List<ModelParameter>? freeVectors = null)
    {
        _freeVectors = freeVectors;
        _observations = observations;
        DensityId = densityId;
        _priors = priors;
        _outcomes = outcomes;
        CoordinateCount = coordinateCount;
        Parameters = Array.AsReadOnly(parameters);

        _steps = CompileSteps([root], out _size, out var connected, out _, useBlocks: true);
        if (connected != parameters.Sum(block => block.Length))
        {
            throw new InvalidOperationException("Every declared parameter must contribute to the log density.");
        }

        // Keep derived quantities off the gradient path and out of every leapfrog step.
        Outputs = Array.AsReadOnly(outputs);
        _outputSteps = CompileSteps(outputs.Select(o => o.Expression).ToArray(),
            out var length, out _, out _outputOffsets);
        OutputWorkspaceLength = length;
        var late = Array.FindIndex(_steps, step => step.Late);
        _firstLate = late < 0 ? _steps.Length : late;
        var factors = _steps.Select(step => step.Blocks).OfType<RowBlocks>().ToArray();
        WorkspaceLength = checked((2 * _size) + factors.Select(blocks => blocks.WorkspaceLength).DefaultIfEmpty().Max());
        RepaysWorkers = Array.Exists(factors, blocks => blocks.RepaysWorkers);
    }

    // Lists every operand before the nodes that use it.
    internal static List<Expr> Order(Expr[] roots)
    {
        // Iterative postorder avoids consuming the call stack for a long sum of likelihoods.
        var order = new List<Expr>();
        var visited = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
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
        if (!order.Exists(node => node.Operation is Operation.LogSumExp or Operation.LogAddExp))
        {
            return allowed;
        }

        var refused = new HashSet<Expr>(roots, ReferenceEqualityComparer.Instance);
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            var isLogSum = node.Operation is Operation.LogSumExp or Operation.LogAddExp;
            var passesOn = node.Operation is Operation.Add or Operation.Subtract or Operation.Sum or Operation.Gather
                or Operation.Concat;
            if (!refused.Contains(node)
                && (isLogSum || passesOn || node.Operation is Operation.Log or Operation.Log1mExp
                    or Operation.Binomial or Operation.BinomialOfLog
                    // A count with a finite logarithm of its rate is possible, so there minus infinity is an overflow.
                    || node is { Operation: Operation.Poisson or Operation.PoissonRange, Right: null }
                        or { Operation: Operation.NegativeBinomial }))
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

    // Blocks keep no values for the nodes inside them, so a caller that reads those values must not use blocks.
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
        var late = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var zeros = LogsOfZero(order, roots);
        var steps = new List<Step>();
        size = 0;
        connected = 0;
        foreach (var node in order)
        {
            var leftActive = node.Left is not null && active.Contains(node.Left);
            var rightActive = node.Right is not null && active.Contains(node.Right);
            if (leftActive || rightActive || node.Operation == Operation.Parameter)
            {
                active.Add(node);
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

            var blocks = members.TryGetValue(node, out var rows) ? new RowBlocks(rows, positions, active, zeros) : null;
            var left = node.Left is null || blocks is not null ? 0 : positions[node.Left];
            var right = node.Right is null ? 0 : positions[node.Right];

            var isLate = blocks is not null || (node.Left is not null && late.Contains(node.Left))
                || (node.Right is not null && late.Contains(node.Right));
            if (isLate)
            {
                late.Add(node);
            }

            // Place factor scratch before the result so the root remains the last value.
            size = checked(size + (node.Process?.WorkspaceLength ?? node.Multivariate?.WorkspaceLength ??
                node.Weights?.WorkspaceLength ?? 0));
            steps.Add(new Step(node, size, left, right, leftActive, rightActive, blocks, isLate,
                zeros.Contains(node)));
            positions.Add(node, size);
            size = checked(size + node.Length);
            if (node.Operation == Operation.Parameter)
            {
                connected += node.Length;
            }
        }

        offsets = roots.Select(root => positions[root]).ToArray();
        return [.. steps];
    }

    internal IReadOnlyList<NamedOutput> Outputs { get; }
    internal int OutputWorkspaceLength { get; }

    internal void EvaluateOutputs(ReadOnlySpan<double> position, Span<double> workspace, VariableDraws[] variables,
        int chain, int draw, int start)
    {
        foreach (var step in _outputSteps)
        {
            var result = workspace.Slice(step.Start, step.Node.Length);
            step.Forward(position, workspace, result);
            if (step.Node.Process is { } process && !Numerics.VectorKernels.AllFinite(result))
            {
                throw new ArithmeticException($"{process.FailureMessage} Failed at chain {chain}, draw {draw}.");
            }
        }

        for (var i = 0; i < Outputs.Count; i++)
        {
            var values = workspace.Slice(_outputOffsets[i], Outputs[i].Expression.Length);
            variables[start + i].Store(chain, draw, values, ParameterTransform.Identity);
        }
    }

    /// <summary>Samples the compiled graph and materializes declared parameters and named outputs.</summary>
    /// <exception cref="InvalidOperationException">Direct gathers in the density omit an element of a free vector
    /// with no other use in the density.</exception>
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => NutsSampler.Sample(this, options, initialPositions, cancellationToken).ToPosterior(cancellationToken);

    /// <inheritdoc/>
    public int CoordinateCount { get; }

    /// <summary>Gets the parameters in the order of their coordinates in an unconstrained position.</summary>
    public IReadOnlyList<ModelParameter> Parameters { get; }

    /// <summary>Gets the number of doubles needed for the values and their derivatives.</summary>
    public int WorkspaceLength { get; }

    // Whether more than one worker can make an evaluation faster.
    internal bool RepaysWorkers { get; }

    /// <summary>Evaluates on the calling thread with a private pooled workspace, safe for simultaneous calls.</summary>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        => Evaluate(position, gradient, workers: 1, out _);

    double IDiagnosedLogDensity.Evaluate(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection)
        => Evaluate(position, gradient, workers: 1, out rejection);

    // The number of workers does not change the result.
    internal double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, int workers, out Rejection rejection)
    {
        var buffer = ArrayPool<double>.Shared.Rent(WorkspaceLength);
        try
        {
            return EvaluateCore(position, gradient, buffer.AsSpan(0, WorkspaceLength), workers > 1 ? buffer : null,
                workers, out rejection);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Evaluates on the calling thread in caller-provided scratch space, overwriting the gradient.</summary>
    /// <remarks>
    /// The three regions must be disjoint. A non-finite graph value or final gradient rejects the
    /// position, returning negative infinity and filling the gradient with NaN. The value and the gradient of
    /// some of the rows count as graph values. <see cref="Functions.LogAddExp"/> says where negative infinity is allowed.
    /// </remarks>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace)
        => EvaluateCore(position, gradient, workspace, null, 1, out _);

    // Other threads can use the workspace only as an array. Null keeps the evaluation on this thread.
    private double EvaluateCore(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace,
        double[]? sharedWorkspace, int workers, out Rejection rejection)
    {
        if (position.Length != CoordinateCount)
        {
            throw new ArgumentException("Incorrect position length.", nameof(position));
        }

        if (gradient.Length != CoordinateCount || position.Overlaps(gradient))
        {
            throw new ArgumentException("Supply separate storage for the full gradient.", nameof(gradient));
        }

        if (workspace.Length < WorkspaceLength || workspace.Overlaps(position) || workspace.Overlaps(gradient))
        {
            throw new ArgumentException("Supply separate storage for the full workspace.", nameof(workspace));
        }

        var values = workspace[.._size];
        var derivatives = workspace.Slice(_size, _size);
        foreach (var step in _steps)
        {
            if (!step.Late && !TryForward(step, position, values))
            {
                rejection = new Rejection(FiniteDensity: false, step.Node.Process);
                return Reject(gradient);
            }
        }

        derivatives.Clear();
        derivatives[^1] = 1;
        for (var i = _steps.Length - 1; i >= 0; i--)
        {
            var step = _steps[i];
            if (step.Blocks is not { } blocks)
            {
                step.Reverse(values, derivatives, gradient);
                continue;
            }

            var factor = sharedWorkspace is not null && blocks.RepaysWorkers
                ? blocks.Evaluate(sharedWorkspace, _size, workers)
                : blocks.Evaluate(values, derivatives, workspace[(2 * _size)..]);
            if (!double.IsFinite(factor))
            {
                rejection = new Rejection(FiniteDensity: false, Process: null);
                return Reject(gradient);
            }

            values[step.Start] = factor;
        }

        for (var i = _firstLate; i < _steps.Length; i++)
        {
            ref readonly var step = ref _steps[i];
            if (step.Late && step.Blocks is null && !TryForward(step, position, values))
            {
                rejection = new Rejection(FiniteDensity: false, Process: null);
                return Reject(gradient);
            }
        }

        rejection = default;
        if (!Numerics.VectorKernels.AllFinite(gradient))
        {
            rejection = new Rejection(FiniteDensity: true, Process: null);
            return Reject(gradient);
        }

        return values[^1];
    }

    // Check the same forward values as EvaluateCore. A later step can turn an infinity back into a finite
    // total. Only factors in blocks run their rows backward, so the workspace holds no usable gradient.
    private double EvaluateDensity(ReadOnlySpan<double> position, Span<double> workspace)
    {
        var values = workspace[.._size];
        foreach (var step in _steps)
        {
            if (step.Blocks is { } blocks)
            {
                values[step.Start] = blocks.Evaluate(values, workspace.Slice(_size, _size), workspace[(2 * _size)..]);
                if (!double.IsFinite(values[step.Start]))
                {
                    return double.NegativeInfinity;
                }
            }
            else if (!TryForward(step, position, values))
            {
                return double.NegativeInfinity;
            }
        }

        return values[^1];
    }

    // Evaluates one step and returns whether every value is finite, or a log of zero where the step allows one.
    private static bool TryForward(in Step step, ReadOnlySpan<double> position, Span<double> values)
    {
        var output = values.Slice(step.Start, step.Node.Length);
        step.Forward(position, values, output);
        return IsAccepted(output, step.AllowsLogOfZero);
    }

    private static bool IsAccepted(ReadOnlySpan<double> values, bool allowsLogOfZero)
    {
        if (Numerics.VectorKernels.AllFinite(values))
        {
            return true;
        }

        if (!allowsLogOfZero)
        {
            return false;
        }

        foreach (var value in values)
        {
            // This is false for NaN too.
            if (!(value < double.PositiveInfinity))
            {
                return false;
            }
        }

        return true;
    }

    private static double Reject(Span<double> gradient)
    {
        gradient.Fill(double.NaN);
        return double.NegativeInfinity;
    }

    // Each operation runs as one kernel over its whole slice. Elementwise arithmetic gives the same bits as
    // the scalar operators. Sums into a broadcast operand run in element order.
    // A late step is a factor in blocks or an addition that needs one. Its value is known only after the reverse pass,
    // which does not read it.
    private readonly record struct Step(Expr Node, int Start, int Left, int Right, bool LeftActive, bool RightActive,
        RowBlocks? Blocks, bool Late, bool AllowsLogOfZero)
    {
        internal void Forward(ReadOnlySpan<double> position, Span<double> values, Span<double> output)
        {
            var x = values.Slice(Left, Node.Left?.Length ?? 0);
            var y = Node.Right is { } right ? values.Slice(Right, right.Length) : default;
            switch (Node.Operation)
            {
                case Operation.Parameter:
                case Operation.Fitted:
                    position.Slice(Node.Offset, Node.Length).CopyTo(output);
                    return;
                case Operation.GaussianProcess:
                    var process = Node.Process!;
                    process.Forward(x, y, values[(Start - process.WorkspaceLength)..Start], output);
                    return;
                case Operation.MultivariateNormal:
                    var normal = Node.Multivariate!;
                    normal.Forward(x, y, values[(Start - normal.WorkspaceLength)..Start], output);
                    return;
                case Operation.SpectralWeights:
                    Node.Weights!.Forward(x, output);
                    return;
                case Operation.Concat:
                    x.CopyTo(output);
                    y.CopyTo(output[x.Length..]);
                    return;
                case Operation.CumulativeSum:
                    var total = new CompensatedSum();
                    for (var i = 0; i < x.Length; i++)
                    {
                        total.Add(x[i]);
                        output[i] = total.Value;
                    }

                    return;
                case Operation.Sum:
                    var sum = 0.0;
                    foreach (var value in x)
                    {
                        sum += value;
                    }

                    output[0] = sum;
                    break;
                case Operation.LogSumExp:
                    output[0] = LogSumKernels.LogSumExp(x);
                    return;
                default:
                    ForwardRows(Node, 0, x, y, output);
                    break;
            }

            if (AllowsLogOfZero)
            {
                RefuseOverflow(Node, x, y, output);
            }
        }

        // Replaces each minus infinity that no log of zero caused with NaN. A finite calculation that overflows has a
        // logarithm too small for a double, and a log-sum must not take it for a probability of zero. An operand with one
        // value per row holds the same rows as the output.
        internal static void RefuseOverflow(Expr node, ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> output)
        {
            if (node.Operation is not (Operation.Add or Operation.Subtract or Operation.Sum or Operation.BinomialOfLog)
                || Numerics.VectorKernels.AllFinite(output))
            {
                return;
            }

            for (var i = 0; i < output.Length; i++)
            {
                if (output[i] != double.NegativeInfinity)
                {
                    continue;
                }

                var left = x[x.Length == 1 ? 0 : i];
                var isLogOfZero = node.Operation switch
                {
                    Operation.Add => double.IsNegativeInfinity(left) || double.IsNegativeInfinity(y[y.Length == 1 ? 0 : i]),
                    Operation.Subtract => double.IsNegativeInfinity(left),
                    Operation.Sum => x.Contains(double.NegativeInfinity),
                    // The operand is the log of a probability. Below 0 the log probability of every count is finite.
                    Operation.BinomialOfLog => !(double.IsFinite(left) && left < 0),
                    _ => true,
                };
                if (!isLogOfZero)
                {
                    output[i] = double.NaN;
                }
            }
        }

        // Writes consecutive rows of a node, starting at the given row. An operand with one value per row holds the
        // same rows. Any other operand is whole.
        internal static void ForwardRows(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
            Span<double> output)
        {
            switch (node.Operation)
            {
                case Operation.Constant:
                    Rows(node, 0, first, output.Length).CopyTo(output);
                    return;
                case Operation.Dot:
                    VectorKernels.MultiplyByColumns(node.Data.AsSpan(first), node.Length, x, output);
                    return;
                case Operation.Gather:
                    var indices = node.Indices.AsSpan(first, output.Length);
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = x[indices[i]];
                    }

                    return;
                case Operation.Add:
                    VectorKernels.Add(x, y, output);
                    return;
                case Operation.Subtract:
                    VectorKernels.Subtract(x, y, output);
                    return;
                case Operation.Multiply:
                    VectorKernels.Multiply(x, y, output);
                    return;
                case Operation.Divide:
                    VectorKernels.Divide(x, y, output);
                    return;
                case Operation.Max:
                case Operation.Min:
                    VectorKernels.Extremum(x, y, output, node.Operation == Operation.Max);
                    return;
                case Operation.LogAddExp:
                    LogSumKernels.LogAddExp(x, y, output);
                    return;
                case Operation.Negate:
                    VectorKernels.Negate(x, output);
                    return;
                case Operation.Exp:
                    ExponentialKernels.Exp(x, output);
                    return;
                case Operation.Sqrt:
                    PinnedPrimitives.Sqrt(x, output);
                    return;
                case Operation.Expm1:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = BinomialKernels.ExpMinusOne(x[i]);
                    }

                    return;
                case Operation.Log1mExp:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = BinomialKernels.LogOneMinusExp(x[i]);
                    }

                    return;
                case Operation.Log:
                    PinnedPrimitives.Log(x, output);
                    return;
                case Operation.PartialCorrelation:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = Math.Tanh(0.5 * x[i]);
                    }

                    return;
                case Operation.LogSechSquaredHalf:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = 2 * PartialCorrelation.LogSechHalf(x[i]);
                    }

                    return;
                case Operation.Logistic:
                    VectorFunctions.Logistic(x, output);
                    return;
                case Operation.BetaShapeFromLogit:
                    BetaShapes.FromLogit(x, y, output);
                    return;
                case Operation.ScaledLogistic:
                    var interval = new Interval(node.Data![0], node.Data[1]);
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = interval.FromCoordinate(x[i]);
                    }

                    return;
                case Operation.LogLogistic:
                    VectorFunctions.LogLogistic(x, output);
                    return;
                case Operation.LogGamma:
                    BetaKernels.LogGamma(x, output);
                    return;
                case Operation.GammaLog:
                case Operation.GammaData:
                    GammaKernels.Evaluate(node, x, y, output);
                    return;
                case Operation.StudentT:
                case Operation.HalfStudentTLog:
                    StudentTKernels.Evaluate(node, x, y, output);
                    return;
                case Operation.StudentTMean:
                case Operation.HalfStudentTMean:
                    StudentTKernels.Mean(node.Operation == Operation.HalfStudentTMean, x, y, output);
                    return;
                case Operation.NegativeBinomial:
                case Operation.NegativeBinomialLog:
                    NegativeBinomialKernels.Evaluate(node.Operation == Operation.NegativeBinomialLog,
                        Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        node.Indices is null ? default : node.Indices.AsSpan(first, output.Length), x, y, output);
                    return;
                case Operation.BetaLogit:
                    // The right operand joins the first shape to the second.
                    var split = node.Right!.Left!.Length;
                    BetaKernels.LogDensity(x, y[..split], y[split..], output);
                    return;
                case Operation.BetaData:
                    BetaKernels.LogDataDensity(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        x, y, output);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), x, y, output);
                    return;
                case Operation.Binomial:
                    BinomialKernels.LogProbability(node.Data, x, isLog: false, output);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.LogProbability(node.Data, x, isLog: true, output);
                    return;
                case Operation.BinomialOfLogit:
                    BinomialKernels.LogitTerms(x, Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), output);
                    return;
                case Operation.PoissonRange:
                    PoissonRangeKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        Rows(node, 2, first, output.Length), x, y, output);
                    return;
                case Operation.Poisson when node.Right is not null:
                    PoissonKernels.LogProbabilityOfLog(Rows(node, 0, first, output.Length),
                        Rows(node, 1, first, output.Length), x, y, output);
                    return;
                case Operation.Poisson:
                    PoissonKernels.LogProbability(Rows(node, 0, first, output.Length), Rows(node, 1, first, output.Length),
                        x, output);
                    return;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        internal void Reverse(ReadOnlySpan<double> values, Span<double> derivatives, Span<double> gradient)
        {
            var width = Node.Left?.Length ?? 0;
            ReadOnlySpan<double> upstream = derivatives.Slice(Start, Node.Length);
            switch (Node.Operation)
            {
                case Operation.Parameter:
                    upstream.CopyTo(gradient[Node.Offset..]);
                    return;
                // A fitted row is fixed throughout a trajectory. Its derivatives are
                // outside the Hamiltonian state and need not be representable.
                case Operation.Fitted:
                case Operation.Constant:
                    return;
            }

            // Derivatives of an operand without parameters never reach the gradient.
            if (!LeftActive && !RightActive)
            {
                return;
            }

            var dx = derivatives.Slice(Left, width);
            var dy = RightActive ? derivatives.Slice(Right, Node.Right!.Length) : default;
            var x = values.Slice(Left, width);
            var y = Node.Right is { } right ? values.Slice(Right, right.Length) : default;
            switch (Node.Operation)
            {
                case Operation.GaussianProcess:
                    var process = Node.Process!;
                    var scratch = (Start - process.WorkspaceLength)..Start;
                    process.Reverse(x, y, values[scratch], upstream, derivatives[scratch], dx, dy);
                    return;
                case Operation.MultivariateNormal:
                    var normal = Node.Multivariate!;
                    var range = (Start - normal.WorkspaceLength)..Start;
                    normal.Reverse(x, y, values[range], upstream, derivatives[range], LeftActive ? dx : default, dy);
                    return;
                case Operation.SpectralWeights:
                    var weights = Node.Weights!;
                    weights.Reverse(x, upstream, derivatives[(Start - weights.WorkspaceLength)..Start], dx);
                    return;
                case Operation.Concat:
                    if (LeftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream[..width]);
                    }

                    if (RightActive)
                    {
                        VectorKernels.Accumulate(dy, upstream[width..]);
                    }

                    return;
                case Operation.Sum:
                    VectorKernels.Add(dx, upstream, dx);
                    return;
                case Operation.CumulativeSum:
                    // Input i appears once in each total from i to the end.
                    var total = new CompensatedSum();
                    for (var i = upstream.Length - 1; i >= 0; i--)
                    {
                        total.Add(upstream[i]);
                        dx[i] += total.Value;
                    }

                    return;
                case Operation.LogSumExp:
                    LogSumKernels.AccumulateLogSumExpDerivative(dx, upstream[0], x);
                    return;
                default:
                    ReverseRows(Node, 0, upstream, values.Slice(Start, Node.Length), x, y, LeftActive ? dx : default, dy);
                    return;
            }
        }

        // Adds the derivatives of the rows that ForwardRows wrote. An operand without parameters has an empty target.
        internal static void ReverseRows(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> output,
            ReadOnlySpan<double> x, ReadOnlySpan<double> y, Span<double> dx, Span<double> dy)
        {
            var leftActive = !dx.IsEmpty;
            var rightActive = !dy.IsEmpty;
            switch (node.Operation)
            {
                case Operation.Dot:
                    // The derivative with respect to the vector is the transposed matrix times the adjoint.
                    for (var j = 0; j < dx.Length; j++)
                    {
                        var column = Rows(node, j, first, upstream.Length);
                        var sum = dx[j] + PinnedPrimitives.Dot(column, upstream);
                        if (!double.IsFinite(sum))
                        {
                            // The products can overflow on their own and still cancel against the adjoint that
                            // other terms have left. Add them to it one at a time, in row order.
                            sum = dx[j];
                            for (var i = 0; i < column.Length; i++)
                            {
                                sum += column[i] * upstream[i];
                            }
                        }

                        dx[j] = sum;
                    }

                    return;
                case Operation.Gather:
                    var indices = node.Indices.AsSpan(first, upstream.Length);
                    for (var i = 0; i < upstream.Length; i++)
                    {
                        dx[indices[i]] += upstream[i];
                    }

                    return;
                case Operation.Add:
                    if (leftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (rightActive)
                    {
                        VectorKernels.Accumulate(dy, upstream);
                    }

                    return;
                case Operation.Subtract or Operation.Divide when ReferenceEquals(node.Left, node.Right):
                    // x − x and x / x are constant wherever the forward pass accepts them. Accumulating
                    // opposite contributions separately can erase earlier derivatives or overflow on 1 / x.
                    return;
                case Operation.Subtract:
                    if (leftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (rightActive)
                    {
                        VectorKernels.AccumulateNegated(dy, upstream);
                    }

                    return;
                case Operation.Multiply:
                    if (leftActive)
                    {
                        VectorKernels.AccumulateProduct(dx, upstream, y);
                    }

                    if (rightActive)
                    {
                        VectorKernels.AccumulateProduct(dy, upstream, x);
                    }

                    return;
                case Operation.LogAddExp:
                    LogSumKernels.AccumulateLogAddExpDerivatives(upstream, x, y, dx, dy);
                    return;
                case Operation.BetaShapeFromLogit:
                    BetaShapes.AccumulateDerivatives(upstream, x, output, dx, dy);
                    return;
                case Operation.Max:
                case Operation.Min:
                    VectorKernels.AccumulateExtremumDerivatives(upstream, x, y, output, dx, dy);
                    return;
                case Operation.GammaLog:
                case Operation.GammaData:
                    GammaKernels.Evaluate(node, x, y, default, upstream, dx, dy);
                    return;
                case Operation.StudentT:
                case Operation.HalfStudentTLog:
                    StudentTKernels.Evaluate(node, x, y, default, upstream, dx, dy);
                    return;
                case Operation.NegativeBinomial:
                case Operation.NegativeBinomialLog:
                    NegativeBinomialKernels.Evaluate(node.Operation == Operation.NegativeBinomialLog,
                        Rows(node, 0, first, upstream.Length), default,
                        node.Indices is null ? default : node.Indices.AsSpan(first, upstream.Length),
                        x, y, default, upstream, dx, dy);
                    return;
                case Operation.BetaLogit:
                    var split = node.Right!.Left!.Length;
                    BetaKernels.AccumulateDensityDerivatives(upstream, x, y[..split], y[split..], dx,
                        rightActive ? dy[..split] : default, rightActive ? dy[split..] : default);
                    return;
                case Operation.BetaData:
                    BetaKernels.AccumulateDataDerivatives(upstream, Rows(node, 0, first, upstream.Length), x, y, dx, dy);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.AccumulateProbabilityDerivatives(upstream, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), x, y, dx, dy);
                    return;
                case Operation.PoissonRange:
                    PoissonRangeKernels.AccumulateDerivatives(upstream, Rows(node, 0, first, upstream.Length),
                        Rows(node, 2, first, upstream.Length), x, output, node.Right is not null, node.Right is null ? dx : dy);
                    return;
                case Operation.Poisson when node.Right is not null:
                    // The rate is the exponential of the right operand, so both depend on the same parameters.
                    VectorKernels.AccumulateNegated(dx, upstream);
                    VectorKernels.AccumulateProduct(dy, upstream, Rows(node, 0, first, upstream.Length));
                    return;
                case Operation.Divide:
                    DivideReverse(upstream, output, dx, dy, x, y);
                    return;
            }

            // The remaining operations are unary, so only the left operand is active.
            switch (node.Operation)
            {
                case Operation.Negate:
                    VectorKernels.AccumulateNegated(dx, upstream);
                    return;
                case Operation.Exp:
                    VectorKernels.AccumulateProduct(dx, upstream, output);
                    return;
                case Operation.Sqrt:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] += output[i] == 0 ? 0 : upstream[i] / (2 * output[i]);
                    }

                    return;
                case Operation.Expm1:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // Adding one back to the result would lose the negative tail.
                        dx[i] += x[i] < BinomialKernels.SmallLogProbability
                            ? LogSumKernels.ScaledExp(upstream[i], x[i]) : upstream[i] * Math.Exp(x[i]);
                    }

                    return;
                case Operation.Log1mExp:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // Divide the weight directly. The reciprocal alone can overflow near zero. Far below zero,
                        // 1 - exp(x) rounds to one and the denominator exp(-x) - 1 can overflow.
                        if (upstream[i] != 0)
                        {
                            dx[i] -= x[i] < BinomialKernels.SmallLogProbability
                                ? LogSumKernels.ScaledExp(upstream[i], x[i]) : upstream[i] / BinomialKernels.ExpMinusOne(-x[i]);
                        }
                    }

                    return;
                case Operation.Log:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        // The log of zero reaches this pass only where a log-sum gave it no weight. A slope that
                        // overflowed further up makes the upstream value NaN, which must still reject the position.
                        dx[i] += x[i] == 0 && upstream[i] == 0 ? 0 : upstream[i] / x[i];
                    }

                    return;
                case Operation.LogGamma:
                    BetaKernels.AccumulateLogGammaDerivative(dx, upstream, x);
                    return;
                case Operation.Binomial:
                    BinomialKernels.AccumulateDerivatives(upstream, node.Data, x, isLog: false, dx);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.AccumulateDerivatives(upstream, node.Data, x, isLog: true, dx);
                    return;
                case Operation.BinomialOfLogit:
                    BinomialKernels.AccumulateLogitDerivatives(x, Rows(node, 0, first, upstream.Length),
                        Rows(node, 1, first, upstream.Length), upstream, dx);
                    return;
                case Operation.Poisson:
                    PoissonKernels.AccumulateDerivatives(upstream, Rows(node, 0, first, upstream.Length), x, dx);
                    return;
                case Operation.PartialCorrelation:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        var e = Math.Exp(-Math.Abs(x[i]));
                        dx[i] += upstream[i] * (2 * e / ((1 + e) * (1 + e)));
                    }

                    return;
                case Operation.LogSechSquaredHalf:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] -= upstream[i] * Math.Tanh(0.5 * x[i]);
                    }

                    return;
                case Operation.LogLogistic:
                    VectorFunctions.AccumulateLogLogisticDerivative(dx, upstream, x);
                    return;
                case Operation.Logistic:
                    // Preserve small derivatives even when the positive-tail probability rounds to one.
                    VectorFunctions.AccumulateLogisticDerivative(dx, upstream, x);
                    return;
                case Operation.ScaledLogistic:
                    var interval = new Interval(node.Data![0], node.Data[1]);
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] += upstream[i] * interval.Derivative(x[i]);
                    }

                    return;
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        // The data of a node are one or more columns with a value for each of its rows.
        private static ReadOnlySpan<double> Rows(Expr node, int column, int first, int count) =>
            node.Data.AsSpan(checked((column * node.Length) + first), count);

        private static void DivideReverse(ReadOnlySpan<double> upstream, ReadOnlySpan<double> quotients, Span<double> dx,
            Span<double> dy, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        {
            var leftActive = !dx.IsEmpty;
            var rightActive = !dy.IsEmpty;
            var sx = x.Length == 1 ? 0 : 1;
            if (rightActive && y.Length == 1)
            {
                // Hold the derivative of a common denominator in a register.
                var denominator = y[0];
                var sum = dy[0];
                for (var i = 0; i < upstream.Length; i++)
                {
                    var scaled = upstream[i] / denominator;
                    if (leftActive)
                    {
                        dx[i * sx] += scaled;
                    }

                    sum -= DivisionContribution(upstream[i], scaled, quotients[i], x[i * sx], denominator);
                }

                dy[0] = sum;
                return;
            }

            var sy = y.Length == 1 ? 0 : 1;
            for (var i = 0; i < upstream.Length; i++)
            {
                var scaled = upstream[i] / y[i * sy];
                if (leftActive)
                {
                    dx[i * sx] += scaled;
                }

                if (rightActive)
                {
                    dy[i * sy] -= DivisionContribution(upstream[i], scaled, quotients[i], x[i * sx], y[i * sy]);
                }
            }
        }

        private static double DivisionContribution(double upstream, double scaled, double quotient, double x, double y)
            => double.IsNormal(scaled) && double.IsNormal(quotient) ? scaled * quotient : DivisionContribution(upstream, x, y);

        // For d(x/y)/dy, either upstream/y or x/y may leave the normal range even
        // though upstream*x/y² fits. Combine the exponents only after the mantissas.
        private static double DivisionContribution(double upstream, double x, double y)
        {
            if (x == 0 || upstream == 0 || !double.IsFinite(upstream))
            {
                return upstream * x;
            }

            var u = Math.ILogB(upstream);
            var a = Math.ILogB(x);
            var b = Math.ILogB(y);
            var denominator = Math.ScaleB(y, -b);
            // Divide twice to avoid rounding the squared denominator before division.
            var ratio = Math.ScaleB(x, -a) / denominator;
            return Math.ScaleB((Math.ScaleB(upstream, -u) * ratio) / denominator, u + a - (2 * b));
        }
    }

    // Unlike double.LogP1, this corrects the rounding error in 1 + x, including when the sum rounds to 1.
    internal static double LogOnePlus(double x)
    {
        var sum = 1 + x;
        return Math.Log(sum) - (((sum - 1) - x) / sum);
    }
}
