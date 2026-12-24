// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>An immutable evaluation order for a scalar log density and its reverse-mode gradient.</summary>
/// <remarks>
/// The forward pass retains each intermediate value. The backward pass adds all downstream contributions
/// before visiting a shared operand. See Baydin et al., Automatic Differentiation in Machine Learning
/// (2018), section 3.2, https://jmlr.org/papers/v18/17-468.html.
/// </remarks>
public sealed partial class CompiledModel : ILogDensity
{
    private readonly Step[] _steps;
    private readonly int _size;

    private readonly Step[] _outputSteps;
    private readonly int[] _outputOffsets;

    // Fitted inputs occupy fixed slots interleaved with new coordinates. Some inputs
    // are needed only for prediction, and a prediction-only batch may have no density.
    internal CompiledModel(UpdatePlan plan)
        : this(plan.Target ?? Expr.Constant(0), plan.CoordinateCount, plan.Parameters, plan.Outputs, null,
            plan.Outcomes, [], plan.DensityId)
    { }

    internal CompiledModel(Expr root, int coordinateCount, ParameterBlock[] parameters, NamedOutput[] outputs,
        ParameterPrior[]? priors, OutcomeSpec[] outcomes, ObservedFactor[] observations, object densityId)
    {
        _observations = observations;
        DensityId = densityId;
        _priors = priors;
        _outcomes = outcomes;
        CoordinateCount = coordinateCount;
        Parameters = Array.AsReadOnly(parameters);

        _steps = CompileSteps([root], out _size, out var connected, out _);
        if (connected != parameters.Sum(block => block.Length))
        {
            throw new InvalidOperationException("Every declared parameter must contribute to the log density.");
        }

        // Keep derived quantities off the gradient path and out of every leapfrog step.
        Outputs = Array.AsReadOnly(outputs);
        _outputSteps = CompileSteps(outputs.Select(o => o.Expression).ToArray(),
            out var length, out _, out _outputOffsets);
        OutputWorkspaceLength = length;
        WorkspaceLength = checked(2 * _size);
    }

    private static Step[] CompileSteps(Expr[] roots, out int size, out int connected, out int[] offsets)
    {
        // Iterative postorder avoids consuming the call stack for a long sum of likelihoods.
        var positions = new Dictionary<Expr, int>(ReferenceEqualityComparer.Instance);
        // Only nodes that depend on a parameter need derivatives in the reverse pass.
        var active = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
        var steps = new List<Step>();
        var stack = new Stack<Expr>();
        foreach (var root in roots)
        {
            stack.Push(root);
        }

        size = 0;
        connected = 0;
        while (stack.TryPeek(out var node))
        {
            if (positions.ContainsKey(node))
            {
                stack.Pop();
                continue;
            }

            if (node.Left is { } a && !positions.ContainsKey(a))
            {
                stack.Push(a);
                continue;
            }

            if (node.Right is { } b && !positions.ContainsKey(b))
            {
                stack.Push(b);
                continue;
            }

            stack.Pop();
            var left = node.Left is null ? 0 : positions[node.Left];
            var right = node.Right is null ? 0 : positions[node.Right];
            var leftActive = node.Left is not null && active.Contains(node.Left);
            var rightActive = node.Right is not null && active.Contains(node.Right);
            if (leftActive || rightActive || node.Operation == Operation.Parameter)
            {
                active.Add(node);
            }

            // Place factor scratch before the result so the root remains the last value.
            size = checked(size + (node.Process?.WorkspaceLength ?? 0));
            steps.Add(new Step(node, size, left, right, leftActive, rightActive));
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

    internal void EvaluateOutputs(ReadOnlySpan<double> position, Span<double> workspace, PosteriorVariable[] variables,
        int chain, int draw, int start)
    {
        foreach (var step in _outputSteps)
        {
            var result = workspace.Slice(step.Start, step.Node.Length);
            step.Forward(position, workspace, result);
            if (step.Node.Process is { } process && !VectorKernels.AllFinite(result))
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
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => NutsSampler.Sample(this, options, initialPositions, cancellationToken).ToPosterior(cancellationToken);

    /// <inheritdoc/>
    public int CoordinateCount { get; }

    /// <summary>Gets the blocks in unconstrained position order.</summary>
    public IReadOnlyList<ParameterBlock> Parameters { get; }

    /// <summary>Gets the number of doubles needed for the values and their derivatives.</summary>
    public int WorkspaceLength { get; }

    /// <summary>Evaluates with a private pooled workspace, safe for simultaneous calls.</summary>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        => EvaluatePooled(position, gradient, out _);

    internal double EvaluatePooled(ReadOnlySpan<double> position, Span<double> gradient, out Rejection rejection)
    {
        var buffer = ArrayPool<double>.Shared.Rent(WorkspaceLength);
        try
        {
            return EvaluateCore(position, gradient, buffer.AsSpan(0, WorkspaceLength), out rejection);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }

    /// <summary>Evaluates in caller-provided scratch space, overwriting the gradient.</summary>
    /// <remarks>
    /// The three regions must be disjoint. A non-finite graph value or final gradient rejects the
    /// position, returning negative infinity and filling the gradient with NaN.
    /// </remarks>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace)
        => EvaluateCore(position, gradient, workspace, out _);

    private double EvaluateCore(ReadOnlySpan<double> position, Span<double> gradient, Span<double> workspace,
        out Rejection rejection)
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
            var output = values.Slice(step.Start, step.Node.Length);
            step.Forward(position, values, output);
            if (!VectorKernels.AllFinite(output))
            {
                rejection = new Rejection(FiniteDensity: false, step.Node.Process);
                return Reject(gradient);
            }
        }

        derivatives.Clear();
        derivatives[^1] = 1;
        for (var i = _steps.Length - 1; i >= 0; i--)
        {
            _steps[i].Reverse(values, derivatives, gradient);
        }

        rejection = default;
        if (!VectorKernels.AllFinite(gradient))
        {
            rejection = new Rejection(FiniteDensity: true, Process: null);
            return Reject(gradient);
        }

        return values[^1];
    }

    private static double Reject(Span<double> gradient)
    {
        gradient.Fill(double.NaN);
        return double.NegativeInfinity;
    }

    // Each operation runs as one kernel over its whole slice. Elementwise arithmetic gives the same bits as
    // the scalar operators. Sums into a broadcast operand run in element order.
    private readonly record struct Step(Expr Node, int Start, int Left, int Right, bool LeftActive, bool RightActive)
    {
        internal void Forward(ReadOnlySpan<double> position, Span<double> values, Span<double> output)
        {
            var width = Node.Left?.Length ?? 0;
            var x = values.Slice(Left, width);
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
                case Operation.Concat:
                    x.CopyTo(output);
                    y.CopyTo(output[width..]);
                    return;
                case Operation.Constant:
                    Node.Data.AsSpan().CopyTo(output);
                    return;
                case Operation.Sum:
                    var sum = 0.0;
                    foreach (var value in x)
                    {
                        sum += value;
                    }

                    output[0] = sum;
                    return;
                case Operation.Dot:
                    VectorKernels.MultiplyByColumns(Node.Data, x, output);
                    return;
                case Operation.Gather:
                    for (var i = 0; i < output.Length; i++)
                    {
                        output[i] = x[Node.Indices![i]];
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
                case Operation.Negate:
                    VectorKernels.Negate(x, output);
                    return;
                case Operation.Exp:
                    TensorPrimitives.Exp(x, output);
                    return;
                case Operation.Log:
                    TensorPrimitives.Log(x, output);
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
                case Operation.LogLogistic:
                    VectorFunctions.LogLogistic(x, output);
                    return;
                case Operation.LogGamma:
                    BetaKernels.LogGamma(x, output);
                    return;
                case Operation.BetaLogit:
                    // The right operand joins the first shape to the second.
                    var split = Node.Right!.Left!.Length;
                    BetaKernels.LogDensity(x, y[..split], y[split..], output);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.LogProbability(Node.Data, x, y, output);
                    return;
                case Operation.Binomial:
                    BinomialKernels.LogProbability(Node.Data, x, isLog: false, output);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.LogProbability(Node.Data, x, isLog: true, output);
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
            var dy = Node.Right is { } right ? derivatives.Slice(Right, right.Length) : default;
            var x = values.Slice(Left, width);
            var y = Node.Right is not null ? values.Slice(Right, dy.Length) : default;
            switch (Node.Operation)
            {
                case Operation.GaussianProcess:
                    var process = Node.Process!;
                    var scratch = (Start - process.WorkspaceLength)..Start;
                    process.Reverse(x, y, values[scratch], upstream, derivatives[scratch], dx, RightActive ? dy : default);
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
                case Operation.Dot:
                    // The derivative with respect to the vector is the transposed matrix times the adjoint.
                    for (var j = 0; j < width; j++)
                    {
                        var column = Node.Data.AsSpan(j * upstream.Length, upstream.Length);
                        var sum = dx[j] + TensorPrimitives.Dot(column, upstream);
                        if (!double.IsFinite(sum))
                        {
                            // The products can overflow on their own and still cancel against the adjoint that
                            // other terms have left. Add them to it one at a time, in row order, as before.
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
                    for (var i = 0; i < upstream.Length; i++)
                    {
                        dx[Node.Indices![i]] += upstream[i];
                    }

                    return;
                case Operation.Add:
                    if (LeftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (RightActive)
                    {
                        VectorKernels.Accumulate(dy, upstream);
                    }

                    return;
                case Operation.Subtract:
                    if (LeftActive)
                    {
                        VectorKernels.Accumulate(dx, upstream);
                    }

                    if (RightActive)
                    {
                        VectorKernels.AccumulateNegated(dy, upstream);
                    }

                    return;
                case Operation.Multiply:
                    if (LeftActive)
                    {
                        VectorKernels.AccumulateProduct(dx, upstream, y);
                    }

                    if (RightActive)
                    {
                        VectorKernels.AccumulateProduct(dy, upstream, x);
                    }

                    return;
                case Operation.BetaLogit:
                    var split = Node.Right!.Left!.Length;
                    BetaKernels.AccumulateDensityDerivatives(upstream, x, y[..split], y[split..], LeftActive ? dx : default,
                        RightActive ? dy[..split] : default, RightActive ? dy[split..] : default);
                    return;
                case Operation.BetaBinomial:
                    BetaKernels.AccumulateProbabilityDerivatives(upstream, Node.Data, x, y, dx, dy);
                    return;
                case Operation.Divide:
                    DivideReverse(upstream, values.Slice(Start, Node.Length), dx, dy, x, y);
                    return;
            }

            // The remaining operations are unary, so only the left operand is active.
            switch (Node.Operation)
            {
                case Operation.Negate:
                    VectorKernels.AccumulateNegated(dx, upstream);
                    return;
                case Operation.Exp:
                    VectorKernels.AccumulateProduct(dx, upstream, values.Slice(Start, Node.Length));
                    return;
                case Operation.Log:
                    for (var i = 0; i < dx.Length; i++)
                    {
                        dx[i] += upstream[i] / x[i];
                    }

                    return;
                case Operation.LogGamma:
                    BetaKernels.AccumulateLogGammaDerivative(dx, upstream, x);
                    return;
                case Operation.Binomial:
                    BinomialKernels.AccumulateDerivatives(upstream, Node.Data, x, isLog: false, dx);
                    return;
                case Operation.BinomialOfLog:
                    BinomialKernels.AccumulateDerivatives(upstream, Node.Data, x, isLog: true, dx);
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
                default:
                    throw new InvalidOperationException("Unknown graph operation.");
            }
        }

        private void DivideReverse(ReadOnlySpan<double> upstream, ReadOnlySpan<double> quotients, Span<double> dx,
            Span<double> dy, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
        {
            var sx = x.Length == 1 ? 0 : 1;
            if (RightActive && y.Length == 1 && Left != Right)
            {
                // Hold the derivative of a common denominator in a register.
                var denominator = y[0];
                var sum = dy[0];
                for (var i = 0; i < upstream.Length; i++)
                {
                    var scaled = upstream[i] / denominator;
                    if (LeftActive)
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
                if (LeftActive)
                {
                    dx[i * sx] += scaled;
                }

                if (RightActive)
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
