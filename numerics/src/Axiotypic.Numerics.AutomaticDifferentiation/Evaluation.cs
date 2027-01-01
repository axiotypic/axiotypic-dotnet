// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>A forward evaluation borrowing the inputs, parameters and workspace supplied to the plan.</summary>
/// <remarks>
/// Get one from <see cref="DifferentiationPlan{T}.Forward"/>. The default value holds no forward pass and borrows
/// nothing. Its output is empty, and both <c>Backward</c> methods throw <see cref="InvalidOperationException"/>.
/// </remarks>
public readonly ref struct Evaluation<T> where T : struct, IFloatingPointIeee754<T>
{
    // Null only in the default value.
    private readonly WorkspaceLayout? _layout;
    private readonly ReadOnlySpan<T> _inputs;
    private readonly ReadOnlySpan<T> _parameters;
    private readonly Span<T> _workspace;

    internal Evaluation(WorkspaceLayout layout, ReadOnlySpan<T> inputs, ReadOnlySpan<T> parameters, Span<T> workspace)
    {
        _layout = layout;
        _inputs = inputs;
        _parameters = parameters;
        _workspace = workspace;

        foreach (var node in layout.Steps)
        {
            var destination = workspace.Slice(layout.ValueOffset(node), node.Length);
            Forward(node, destination);
            CheckOverflow(destination);
        }
    }

    /// <summary>The output in row-major order. Valid until the workspace is reused for another evaluation.</summary>
    /// <remarks>Empty for the default value. The output of a real evaluation has at least one element.</remarks>
    public ReadOnlySpan<T> Output => _layout is null ? default : Value(_layout.Output);

    private WorkspaceLayout Layout => _layout ?? throw new InvalidOperationException(
        "This evaluation holds no forward pass. Call DifferentiationPlan<T>.Forward first and use its result.");

    /// <summary>Differentiates a scalar output with a seed of one.</summary>
    /// <exception cref="InvalidOperationException">
    /// The output has more than one element, or this is the default value, which holds no forward pass.
    /// </exception>
    /// <exception cref="OverflowException">An operation produced a nonfinite derivative.</exception>
    public Gradients<T> Backward()
    {
        if (Layout.Output.Length != 1)
        {
            throw new InvalidOperationException("A nonscalar output requires an explicit gradient.");
        }

        return Backward([T.One]);
    }

    /// <summary>Computes the vector-Jacobian product for the supplied row-major output gradient.</summary>
    /// <remarks>
    /// A new call replaces the previous gradients. It leaves the output and saved forward values
    /// intact. The seed can be the output itself but must not overlap derivative scratch storage.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The seed has the wrong length, is not finite, or overlaps derivative scratch storage.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// This is the default value, which holds no forward pass. The seed does not matter.
    /// </exception>
    /// <exception cref="OverflowException">An operation produced a nonfinite derivative.</exception>
    public Gradients<T> Backward(scoped ReadOnlySpan<T> outputGradient)
    {
        var layout = Layout;
        if (outputGradient.Length != layout.Output.Length)
        {
            throw new ArgumentException("Supply one derivative per output element.", nameof(outputGradient));
        }

        var scratch = _workspace[layout.SavedLength..];
        if (outputGradient.Overlaps(scratch))
        {
            throw new ArgumentException("The seed overlaps gradient storage.", nameof(outputGradient));
        }

        RequireFinite(outputGradient, nameof(outputGradient));
        var slots = scratch[..(_inputs.Length + _parameters.Length)];
        slots.Clear();
        outputGradient.CopyTo(Gradient(layout.Output));

        var steps = layout.Steps;
        for (var i = steps.Length - 1; i >= 0; i--)
        {
            var node = steps[i];
            var derivative = Gradient(node);
            CheckOverflow(derivative);
            // An intermediate block may still hold an unrelated activation or derivative.
            // Clear it only at the first contribution, before either operand can write.
            var left = node.Left!;
            if (layout.FirstContribution(left, node))
            {
                Gradient(left).Clear();
            }

            if (node.Right is { } right && right != left && layout.FirstContribution(right, node))
            {
                Gradient(right).Clear();
            }

            Reverse(node, derivative);
        }

        CheckOverflow(slots);
        return new Gradients<T>(slots[.._inputs.Length], slots[_inputs.Length..]);
    }

    internal static void RequireFinite(ReadOnlySpan<T> values, string name)
    {
        // IsFiniteAll returns false for an empty span, and a graph can have no inputs or no parameters.
        if (!values.IsEmpty && !TensorPrimitives.IsFiniteAll(values))
        {
            throw new ArgumentException("All elements must be finite.", name);
        }
    }

    // Finite operands give a nonfinite result only if the arithmetic overflows. No result is empty.
    private static void CheckOverflow(ReadOnlySpan<T> results)
    {
        if (!TensorPrimitives.IsFiniteAll(results))
        {
            throw new OverflowException("An operation produced a nonfinite value or derivative.");
        }
    }

    private ReadOnlySpan<T> Value(Variable node)
    {
        if (node is Slot slot)
        {
            var buffer = node.Kind == Operation.Input ? _inputs : _parameters;
            return buffer.Slice(slot.Offset, node.Length);
        }

        return _workspace.Slice(Layout.ValueOffset(node), node.Length);
    }

    private Span<T> Gradient(Variable node) =>
        _workspace.Slice(Layout.GradientOffset(node), node.Length);

    private void Forward(Variable node, Span<T> destination)
    {
        var left = node.Left!;
        var x = Value(left);
        switch (node.Kind)
        {
            case Operation.MatMul:
                var right = node.Right!;
                Matrix.Multiply(MatrixView(x, left), MatrixView(Value(right), right), MatrixOutput(destination, node));
                break;
            case Operation.Add:
            case Operation.Multiply:
                BroadcastKernels.Evaluate(node, x, Value(node.Right!), destination);
                break;
            case Operation.Relu:
                PinnedPrimitives.Max(x, T.Zero, destination);
                break;
            case Operation.Sum:
                destination[0] = PinnedPrimitives.Sum(x);
                break;
            case Operation.GatherRows:
                for (var i = 0; i < node.Rows; i++)
                {
                    var start = node.Indices![i] * node.Columns;
                    x.Slice(start, node.Columns).CopyTo(destination[(i * node.Columns)..]);
                }

                break;
            default:
                throw new UnreachableException($"No rule for {node.Kind}.");
        }
    }

    private void Reverse(Variable node, ReadOnlySpan<T> derivative)
    {
        var left = node.Left!;
        var dx = Gradient(left);
        switch (node.Kind)
        {
            case Operation.MatMul:
                var right = node.Right!;
                var dy = MatrixView(derivative, node);
                // Accumulate both products, including when a parameter appears on both sides.
                Matrix.Multiply(dy, MatrixView(Value(right), right), MatrixOutput(dx, left),
                    T.One, T.One, transposeRight: true);
                Matrix.Multiply(MatrixView(Value(left), left), dy, MatrixOutput(Gradient(right), right),
                    T.One, T.One, transposeLeft: true);
                break;
            case Operation.Add:
                ReadOnlySpan<T> one = [T.One];
                BroadcastKernels.Accumulate(node, derivative, left, dx, other: null, one);
                BroadcastKernels.Accumulate(node, derivative, node.Right!, Gradient(node.Right!), other: null, one);
                break;
            case Operation.Multiply:
                right = node.Right!;
                BroadcastKernels.Accumulate(node, derivative, left, dx, right, Value(right));
                BroadcastKernels.Accumulate(node, derivative, right, Gradient(right), left, Value(left));
                break;
            case Operation.Relu:
                AddWherePositive(Value(node), derivative, dx);
                break;
            case Operation.Sum:
                PinnedPrimitives.Add(dx, derivative[0], dx);
                break;
            case Operation.GatherRows:
                for (var i = 0; i < node.Rows; i++)
                {
                    var target = dx.Slice(node.Indices![i] * node.Columns, node.Columns);
                    PinnedPrimitives.Add(target, derivative.Slice(i * node.Columns, node.Columns), target);
                }

                break;
            default:
                throw new UnreachableException($"No rule for {node.Kind}.");
        }
    }

    private static void AddWherePositive(ReadOnlySpan<T> activation, ReadOnlySpan<T> derivative, Span<T> gradient)
    {
        var i = 0;
        for (; i <= gradient.Length - Vector<T>.Count; i += Vector<T>.Count)
        {
            var target = gradient[i..];
            var positive = Vector.GreaterThan(new Vector<T>(activation[i..]), Vector<T>.Zero);
            (new Vector<T>(target) + (new Vector<T>(derivative[i..]) & positive)).CopyTo(target);
        }

        for (; i < gradient.Length; i++)
        {
            if (activation[i] > T.Zero)
            {
                gradient[i] += derivative[i];
            }
        }
    }

    private static ReadOnlyTensorSpan<T> MatrixView(ReadOnlySpan<T> values, Variable node) =>
        new(values, [node.Rows, node.Columns]);

    private static TensorSpan<T> MatrixOutput(Span<T> values, Variable node) =>
        new(values, [node.Rows, node.Columns]);
}
