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
        : this(plan.Target ?? Expr.Constant(0), plan.Dimension, plan.Parameters, plan.Outputs, null,
            plan.Outcomes, [], plan.DensityId)
    { }

    internal CompiledModel(Expr root, int dimension, ParameterBlock[] parameters, NamedOutput[] outputs,
        ParameterPrior[]? priors, OutcomeSpec[] outcomes, ObservedFactor[] observations, object densityId)
    {
        _observations = observations;
        DensityId = densityId;
        _priors = priors;
        _outcomes = outcomes;
        Dimension = dimension;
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
            steps.Add(new Step(node, size, left, right));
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
            step.Forward(position, workspace, workspace.Slice(step.Start, step.Node.Length));
        }

        for (var i = 0; i < Outputs.Count; i++)
        {
            var values = workspace.Slice(_outputOffsets[i], Outputs[i].Expression.Length);
            variables[start + i].Store(chain, draw, values, ParameterTransform.Identity);
        }
    }

    /// <summary>Samples the compiled graph and materialises declared parameters and named outputs.</summary>
    public Posterior Sample(NutsOptions options, IReadOnlyList<double[]>? initialPositions = null,
        CancellationToken cancellationToken = default)
        => NutsSampler.Sample(this, options, initialPositions, cancellationToken).ToPosterior(cancellationToken);

    /// <inheritdoc/>
    public int Dimension { get; }

    /// <summary>Gets the blocks in unconstrained position order.</summary>
    public IReadOnlyList<ParameterBlock> Parameters { get; }

    /// <summary>Gets the number of doubles needed for the values and their derivatives.</summary>
    public int WorkspaceLength { get; }

    /// <summary>Evaluates with a private pooled workspace, safe for simultaneous calls.</summary>
    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        var buffer = ArrayPool<double>.Shared.Rent(WorkspaceLength);
        try
        {
            return Evaluate(position, gradient, buffer.AsSpan(0, WorkspaceLength));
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
    {
        if (position.Length != Dimension)
        {
            throw new ArgumentException("Incorrect position length.", nameof(position));
        }

        if (gradient.Length != Dimension || position.Overlaps(gradient))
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
            foreach (var value in output)
            {
                if (!double.IsFinite(value))
                {
                    return Reject(gradient);
                }
            }
        }

        derivatives.Clear();
        derivatives[^1] = 1;
        for (var i = _steps.Length - 1; i >= 0; i--)
        {
            _steps[i].Reverse(values, derivatives, gradient);
        }

        foreach (var partial in gradient)
        {
            if (!double.IsFinite(partial))
            {
                return Reject(gradient);
            }
        }

        return values[^1];
    }

    private static double Reject(Span<double> gradient)
    {
        gradient.Fill(double.NaN);
        return double.NegativeInfinity;
    }

    private readonly record struct Step(Expr Node, int Start, int Left, int Right)
    {
        internal void Forward(ReadOnlySpan<double> position, ReadOnlySpan<double> values, Span<double> output)
        {
            var width = Node.Left?.Length ?? 0;
            switch (Node.Operation)
            {
                case Operation.Parameter:
                case Operation.Fitted:
                    position.Slice(Node.Offset, Node.Length).CopyTo(output);
                    return;
                case Operation.Concat:
                    values.Slice(Left, width).CopyTo(output);
                    values.Slice(Right, output.Length - width).CopyTo(output[width..]);
                    return;
                case Operation.Constant:
                    Node.Data.AsSpan().CopyTo(output);
                    return;
                case Operation.Sum:
                    var sum = 0.0;
                    for (var j = 0; j < width; j++)
                    {
                        sum += values[Left + j];
                    }

                    output[0] = sum;
                    return;
                case Operation.Dot:
                    for (var i = 0; i < Node.Length; i++)
                    {
                        output[i] = TensorPrimitives.Dot(Node.Data.AsSpan(i * width, width), values.Slice(Left, width));
                    }

                    return;
                case Operation.Gather:
                    for (var i = 0; i < Node.Length; i++)
                    {
                        output[i] = values[Left + Node.Indices![i]];
                    }

                    return;
            }

            for (var i = 0; i < Node.Length; i++)
            {
                var x = values[Left + (width == 1 ? 0 : i)];
                var y = Node.Right is null ? 0 : values[Right + (Node.Right.Length == 1 ? 0 : i)];
                output[i] = Node.Operation switch
                {
                    Operation.Add => x + y,
                    Operation.Subtract => x - y,
                    Operation.Multiply => x * y,
                    Operation.Divide => x / y,
                    Operation.Negate => -x,
                    Operation.Exp => Math.Exp(x),
                    Operation.Log => Math.Log(x),
                    Operation.PartialCorrelation => Math.Tanh(0.5 * x),
                    Operation.LogSechSquaredHalf => 2 * PartialCorrelation.LogSechHalf(x),
                    Operation.Logistic => InverseLogit(x),
                    Operation.LogLogistic => Math.Min(x, 0) - LogOnePlus(Math.Exp(-Math.Abs(x))),
                    _ => throw new InvalidOperationException("Unknown graph operation."),
                };
            }
        }

        internal void Reverse(ReadOnlySpan<double> values, Span<double> derivatives, Span<double> gradient)
        {
            var width = Node.Left?.Length ?? 0;
            switch (Node.Operation)
            {
                case Operation.Parameter:
                    derivatives.Slice(Start, Node.Length).CopyTo(gradient[Node.Offset..]);
                    return;
                case Operation.Concat:
                    for (var i = 0; i < Node.Length; i++)
                    {
                        derivatives[i < width ? Left + i : Right + i - width] += derivatives[Start + i];
                    }

                    return;
                // A fitted row is fixed throughout a trajectory. Its derivatives are
                // outside the Hamiltonian state and need not be representable.
                case Operation.Fitted:
                case Operation.Constant:
                    return;
                case Operation.Sum:
                    for (var j = 0; j < width; j++)
                    {
                        derivatives[Left + j] += derivatives[Start];
                    }

                    return;
                case Operation.Dot:
                    // The derivative with respect to the vector is the transposed matrix times the adjoint.
                    var target = derivatives.Slice(Left, width);
                    for (var i = 0; i < Node.Length; i++)
                    {
                        TensorPrimitives.MultiplyAdd(Node.Data.AsSpan(i * width, width), derivatives[Start + i], target, target);
                    }

                    return;
                case Operation.Gather:
                    for (var i = 0; i < Node.Length; i++)
                    {
                        derivatives[Left + Node.Indices![i]] += derivatives[Start + i];
                    }

                    return;
            }

            for (var i = 0; i < Node.Length; i++)
            {
                var a = Left + (width == 1 ? 0 : i);
                var b = Right + (Node.Right?.Length == 1 ? 0 : i);
                var upstream = derivatives[Start + i];
                switch (Node.Operation)
                {
                    case Operation.Add:
                        derivatives[a] += upstream;
                        derivatives[b] += upstream;
                        break;
                    case Operation.Subtract:
                        derivatives[a] += upstream;
                        derivatives[b] -= upstream;
                        break;
                    case Operation.Multiply:
                        derivatives[a] += upstream * values[b];
                        derivatives[b] += upstream * values[a];
                        break;
                    case Operation.Divide:
                        var scaled = upstream / values[b];
                        derivatives[a] += scaled;
                        var quotient = values[Start + i];
                        derivatives[b] -= double.IsNormal(scaled) && double.IsNormal(quotient)
                            ? scaled * quotient
                            : DivisionContribution(upstream, values[a], values[b]);
                        break;
                    case Operation.Negate:
                        derivatives[a] -= upstream;
                        break;
                    case Operation.Exp:
                        derivatives[a] += upstream * values[Start + i];
                        break;
                    case Operation.Log:
                        derivatives[a] += upstream / values[a];
                        break;
                    case Operation.PartialCorrelation:
                        var e = Math.Exp(-Math.Abs(values[a]));
                        derivatives[a] += upstream * (2 * e / ((1 + e) * (1 + e)));
                        break;
                    case Operation.LogSechSquaredHalf:
                        derivatives[a] -= upstream * Math.Tanh(0.5 * values[a]);
                        break;
                    case Operation.LogLogistic:
                        derivatives[a] += upstream * InverseLogit(-values[a]);
                        break;
                    case Operation.Logistic:
                        // Preserve small derivatives even when the positive-tail probability rounds to one.
                        var tail = Math.Exp(-Math.Abs(values[a]));
                        derivatives[a] += upstream * (tail / ((1 + tail) * (1 + tail)));
                        break;
                    default:
                        throw new InvalidOperationException("Unknown graph operation.");
                }
            }
        }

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

        private static double InverseLogit(double value)
        {
            var tail = Math.Exp(-Math.Abs(value));
            return value < 0 ? tail / (1 + tail) : 1 / (1 + tail);
        }
    }

    // Unlike double.LogP1, this corrects the rounding error in 1 + x, including when the sum rounds to 1.
    internal static double LogOnePlus(double x)
    {
        var sum = 1 + x;
        return Math.Log(sum) - (((sum - 1) - x) / sum);
    }
}
