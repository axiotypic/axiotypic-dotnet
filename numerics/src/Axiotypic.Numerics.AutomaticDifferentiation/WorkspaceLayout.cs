// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>The operations that one output needs, in order, and where each value and gradient goes.</summary>
/// <remarks>
/// A workspace holds three areas in turn: the output and the values that a reverse pass reads, the gradients of all
/// input and parameter slots, and blocks that other values and gradients share. A reverse pass writes only to the last
/// two areas, so several can follow one forward pass.
/// </remarks>
internal sealed class WorkspaceLayout
{
    private readonly Location[] _locations;
    private readonly Variable[] _steps;

    internal WorkspaceLayout(List<Variable> nodes, Variable output, int inputLength, int parameterLength)
    {
        Output = output;
        _locations = new Location[output.Id + 1];
        MarkUses(nodes);
        _steps = [.. nodes.Take(_locations.Length).Where(node => node is not Slot && IsNeeded(node))];
        SavedLength = PlaceSavedValues();
        var sharedStart = checked(SavedLength + inputLength + parameterLength);
        foreach (var slot in nodes.Take(_locations.Length).OfType<Slot>())
        {
            var start = slot.Kind == Operation.Input ? SavedLength : SavedLength + inputLength;
            _locations[slot.Id].Gradient = start + slot.Offset;
        }

        Length = PlaceSharedBlocks(sharedStart);
    }

    internal Variable Output { get; }

    /// <summary>Number of elements at the start of the workspace that a reverse pass leaves unchanged.</summary>
    internal int SavedLength { get; }

    /// <summary>Number of elements in the whole workspace.</summary>
    internal int Length { get; }

    /// <summary>The operations that the output needs. Each one follows its operands.</summary>
    internal ReadOnlySpan<Variable> Steps => _steps;

    /// <summary>Offset of the value of an operation. The caller's own buffers hold the values of slots.</summary>
    internal int ValueOffset(Variable node) => _locations[node.Id].Value;

    internal int GradientOffset(Variable node) => _locations[node.Id].Gradient;

    /// <summary>Returns whether a consumer is the first to add to an operand's shared block in a reverse pass.</summary>
    internal bool FirstContribution(Variable operand, Variable consumer) =>
        operand is not Slot && _locations[operand.Id].LastUse == consumer.Id;

    private bool IsNeeded(Variable node) => node == Output || _locations[node.Id].LastUse != 0;

    // Each operand precedes its consumers, so one backward walk reaches everything that the output needs.
    private void MarkUses(List<Variable> nodes)
    {
        _locations[Output.Id].Saved = true;
        for (var i = Output.Id; i >= 0; i--)
        {
            var node = nodes[i];
            if (!IsNeeded(node))
            {
                continue;
            }

            // In reverse, a ReLU reads the sign of its output and a product reads both operands.
            _locations[i].Saved |= node.Kind == Operation.Relu;
            Visit(node.Left);
            Visit(node.Right);

            void Visit(Variable? operand)
            {
                if (operand is not null)
                {
                    ref var location = ref _locations[operand.Id];
                    location.LastUse = Math.Max(location.LastUse, i);
                    location.Saved |= node.Kind is Operation.Multiply or Operation.MatMul;
                }
            }
        }
    }

    private int PlaceSavedValues()
    {
        var length = 0;
        foreach (var node in _steps)
        {
            ref var location = ref _locations[node.Id];
            if (location.Saved)
            {
                location.Value = length;
                length = checked(length + node.Length);
            }
        }

        return length;
    }

    // A temporary value lives from its operation to its last consumer. Its gradient lives over the same steps in
    // reverse, so both can use one block. A later operation of equal length can take the block after that consumer.
    private int PlaceSharedBlocks(int length)
    {
        var available = new Dictionary<int, Stack<int>>();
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

            ref var location = ref _locations[node.Id];
            location.Gradient = offset;
            if (!location.Saved)
            {
                location.Value = offset;
            }

            Release(node.Left!);
            if (node.Right is not null && node.Right != node.Left)
            {
                Release(node.Right);
            }

            void Release(Variable operand)
            {
                if (operand is not Slot && _locations[operand.Id].LastUse == node.Id)
                {
                    available[operand.Length].Push(_locations[operand.Id].Gradient);
                }
            }
        }

        return length;
    }

    private struct Location
    {
        internal int Value;
        internal int Gradient;

        // The ID of the last consumer, or zero if there is none. A consumer follows its operands, so its ID is not zero.
        internal int LastUse;

        // Whether a reverse pass reads the value, or the caller does. Slots ignore this.
        internal bool Saved;
    }
}
