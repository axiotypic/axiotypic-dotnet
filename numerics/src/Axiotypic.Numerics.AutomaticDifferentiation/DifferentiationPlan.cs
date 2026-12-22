// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>An immutable schedule. Use separate workspaces for simultaneous evaluations.</summary>
public sealed class DifferentiationPlan<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly Location[] _locations;
    private readonly Variable[] _steps;
    private readonly int _savedLength;

    internal DifferentiationPlan(List<Variable> nodes, Variable output, int inputLength, int parameterLength)
    {
        InputLength = inputLength;
        ParameterLength = parameterLength;
        Output = output;

        // Each operand precedes its consumer. Walking backward marks only reachable operations.
        // Products need both inputs in reverse, while ReLU needs just the sign of its output.
        _locations = new Location[output.Id + 1];
        var saved = new bool[_locations.Length];
        saved[output.Id] = true;
        for (var i = output.Id; i >= 0; i--)
        {
            if (i != output.Id && _locations[i].LastUse == 0)
            {
                continue;
            }

            var node = nodes[i];
            saved[i] |= node.Kind == Operation.Relu;
            Visit(node.Left);
            Visit(node.Right);

            void Visit(Variable? operand)
            {
                if (operand is null)
                {
                    return;
                }

                ref var location = ref _locations[operand.Id];
                location.LastUse = Math.Max(location.LastUse, i);
                saved[operand.Id] |= node.Kind is Operation.Multiply or Operation.MatMul;
            }
        }

        var steps = new List<Variable>();
        for (var i = 0; i <= output.Id; i++)
        {
            var node = nodes[i];
            if (node is Slot slot)
            {
                _locations[i].Gradient = node.Kind == Operation.Input ? slot.Offset : checked(inputLength + slot.Offset);
            }
            else if (i == output.Id || _locations[i].LastUse != 0)
            {
                steps.Add(node);
                if (saved[i])
                {
                    _locations[i].Value = _savedLength;
                    _savedLength = checked(_savedLength + node.Length);
                }
            }
        }

        _steps = steps.ToArray();

        // A temporary lives from its definition to its last consumer. Its gradient lives over
        // the same interval in reverse. Reuse equal-size blocks for both, keeping saved values
        // separate so one forward pass can serve several different gradient seeds.
        var available = new Dictionary<int, Stack<int>>();
        var length = checked(inputLength + parameterLength);
        foreach (var node in _steps)
        {
            if (!available.TryGetValue(node.Length, out var blocks))
            {
                blocks = new Stack<int>();
                available.Add(node.Length, blocks);
            }

            if (!blocks.TryPop(out var offset))
            {
                offset = length;
                length = checked(length + node.Length);
            }

            _locations[node.Id].Gradient = offset;
            if (!saved[node.Id])
            {
                _locations[node.Id].Value = checked(_savedLength + offset);
            }

            Release(node.Left!);
            if (node.Right is not null && node.Right != node.Left)
            {
                Release(node.Right);
            }

            void Release(Variable operand)
            {
                ref var location = ref _locations[operand.Id];
                if (operand is not Slot && location.LastUse == node.Id)
                {
                    available[operand.Length].Push(location.Gradient);
                }
            }
        }

        WorkspaceLength = checked(_savedLength + length);
    }

    /// <summary>Number of input elements across all declared input slots.</summary>
    public int InputLength { get; }

    /// <summary>Number of parameter elements, counting a shared slot once.</summary>
    public int ParameterLength { get; }

    /// <summary>Required number of workspace elements for forward and reverse evaluation together.</summary>
    public int WorkspaceLength { get; }

    /// <summary>The matrix selected when the plan was compiled.</summary>
    public Variable Output { get; }

    internal ReadOnlySpan<Variable> Steps => _steps;
    internal int SavedLength => _savedLength;
    internal int ValueOffset(Variable node) => _locations[node.Id].Value;
    internal int GradientOffset(Variable node) => _locations[node.Id].Gradient;
    internal bool FirstContribution(Variable node, Variable consumer) =>
        node is not Slot && _locations[node.Id].LastUse == consumer.Id;

    /// <summary>Evaluates the plan and borrows the supplied buffers for subsequent reverse passes.</summary>
    /// <remarks>
    /// Keep inputs and parameters unchanged until the last reverse pass. Reusing the workspace
    /// invalidates the evaluation and all its views. Each buffer is a flat row-major sequence.
    /// </remarks>
    public Evaluation<T> Forward(ReadOnlySpan<T> inputs, ReadOnlySpan<T> parameters, Span<T> workspace)
    {
        if (inputs.Length != InputLength)
        {
            throw new ArgumentException("Expected the compiled input length.", nameof(inputs));
        }

        if (parameters.Length != ParameterLength)
        {
            throw new ArgumentException("Expected the compiled parameter length.", nameof(parameters));
        }

        if (workspace.Length < WorkspaceLength)
        {
            throw new ArgumentException("Insufficient workspace.", nameof(workspace));
        }

        workspace = workspace[..WorkspaceLength];
        if (inputs.Overlaps(workspace) || parameters.Overlaps(workspace))
        {
            throw new ArgumentException("Workspace must be disjoint from inputs and parameters.", nameof(workspace));
        }

        Validate(inputs, nameof(inputs));
        Validate(parameters, nameof(parameters));
        return new Evaluation<T>(this, inputs, parameters, workspace);
    }

    internal static void Validate(ReadOnlySpan<T> values, string? name = null)
    {
        if (!values.IsEmpty && !TensorPrimitives.IsFiniteAll(values))
        {
            if (name is null)
            {
                throw new OverflowException("An operation produced a nonfinite value or derivative.");
            }

            throw new ArgumentException("All elements must be finite.", name);
        }
    }

    private struct Location
    {
        internal int Value;
        internal int Gradient;
        internal int LastUse;
    }
}
