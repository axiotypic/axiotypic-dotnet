// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>A forward evaluation borrowing the inputs, parameters and workspace supplied to the plan.</summary>
public readonly ref struct Evaluation<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly WorkspaceLayout _layout;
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
    public ReadOnlySpan<T> Output => Value(_layout.Output);

    /// <summary>Differentiates a scalar output with a seed of one.</summary>
    public Gradients<T> Backward()
    {
        if (_layout.Output.Length != 1)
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
    public Gradients<T> Backward(scoped ReadOnlySpan<T> outputGradient)
    {
        if (outputGradient.Length != _layout.Output.Length)
        {
            throw new ArgumentException("Supply one derivative per output element.", nameof(outputGradient));
        }

        var scratch = _workspace[_layout.SavedLength..];
        if (outputGradient.Overlaps(scratch))
        {
            throw new ArgumentException("The seed overlaps gradient storage.", nameof(outputGradient));
        }

        RequireFinite(outputGradient, nameof(outputGradient));
        var slots = scratch[..(_inputs.Length + _parameters.Length)];
        slots.Clear();
        outputGradient.CopyTo(Gradient(_layout.Output));

        var steps = _layout.Steps;
        for (var i = steps.Length - 1; i >= 0; i--)
        {
            var node = steps[i];
            var derivative = Gradient(node);
            CheckOverflow(derivative);
            // An intermediate block may still hold an unrelated activation or derivative.
            // Clear it only at the first contribution, before either operand can write.
            var left = node.Left!;
            if (_layout.FirstContribution(left, node))
            {
                Gradient(left).Clear();
            }

            if (node.Right is { } right && right != left && _layout.FirstContribution(right, node))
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

        return _workspace.Slice(_layout.ValueOffset(node), node.Length);
    }

    private Span<T> Gradient(Variable node) =>
        _workspace.Slice(_layout.GradientOffset(node), node.Length);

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
                Elementwise(node, destination, reverse: false);
                break;
            case Operation.Relu:
                TensorPrimitives.Max(x, T.Zero, destination);
                break;
            case Operation.Sum:
                destination[0] = TensorPrimitives.Sum(x);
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

    private void Reverse(Variable node, Span<T> derivative)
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
            case Operation.Multiply:
                Elementwise(node, derivative, reverse: true);
                break;
            case Operation.Relu:
                var activation = Value(node);
                for (var i = 0; i < dx.Length; i++)
                {
                    if (activation[i] > T.Zero)
                    {
                        dx[i] += derivative[i];
                    }
                }

                break;
            case Operation.Sum:
                TensorPrimitives.Add(dx, derivative[0], dx);
                break;
            case Operation.GatherRows:
                for (var i = 0; i < node.Rows; i++)
                {
                    var target = dx.Slice(node.Indices![i] * node.Columns, node.Columns);
                    TensorPrimitives.Add(target, derivative.Slice(i * node.Columns, node.Columns), target);
                }

                break;
            default:
                throw new UnreachableException($"No rule for {node.Kind}.");
        }
    }

    private void Elementwise(Variable node, Span<T> result, bool reverse)
    {
        var left = node.Left!;
        var right = node.Right!;
        var multiply = node.Kind == Operation.Multiply;
        var x = !reverse || multiply ? Value(left) : default;
        var y = !reverse || multiply ? Value(right) : default;
        var dx = reverse ? Gradient(left) : default;
        var dy = reverse ? Gradient(right) : default;
        var k = 0;
        for (var i = 0; i < node.Rows; i++)
        {
            var a = left.Rows == 1 ? 0 : i * left.Columns;
            var b = right.Rows == 1 ? 0 : i * right.Columns;
            for (var j = 0; j < node.Columns; j++, k++)
            {
                if (reverse)
                {
                    dx[a] += multiply ? result[k] * y[b] : result[k];
                    dy[b] += multiply ? result[k] * x[a] : result[k];
                }
                else
                {
                    result[k] = multiply ? x[a] * y[b] : x[a] + y[b];
                }

                a += left.Columns == 1 ? 0 : 1;
                b += right.Columns == 1 ? 0 : 1;
            }
        }
    }

    private static ReadOnlyTensorSpan<T> MatrixView(ReadOnlySpan<T> values, Variable node) =>
        new(values, [node.Rows, node.Columns]);

    private static TensorSpan<T> MatrixOutput(Span<T> values, Variable node) =>
        new(values, [node.Rows, node.Columns]);
}

/// <summary>Row-major slot derivatives. Borrow these until the next backward pass or workspace reuse.</summary>
public readonly ref struct Gradients<T>
{
    internal Gradients(ReadOnlySpan<T> inputs, ReadOnlySpan<T> parameters)
    {
        Inputs = inputs;
        Parameters = parameters;
    }

    public ReadOnlySpan<T> Inputs { get; }
    public ReadOnlySpan<T> Parameters { get; }
}
