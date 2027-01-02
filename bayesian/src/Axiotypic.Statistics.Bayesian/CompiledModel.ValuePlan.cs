// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Gets the declarations that the sampler can move in another form.</summary>
    internal CoordinateChoice[] CoordinateChoices { get; init; } = [];

    /// <summary>Evaluates a few expressions of a model at a position, and carries derivatives with respect to them back to the coordinates.</summary>
    internal sealed class ValuePlan
    {
        private readonly Step[] _steps;
        private readonly int[] _offsets;
        private readonly int _size;

        internal ValuePlan(params Expr[] values) => _steps = CompileSteps(values, out _size, out _, out _offsets);

        /// <summary>Gets the length of the workspace for the values and their derivatives.</summary>
        internal int WorkspaceLength => 2 * _size;

        /// <summary>Gets where each parameter that the expressions read starts.</summary>
        internal IEnumerable<int> ParameterOffsets =>
            _steps.Where(step => step.Node.Operation == Operation.Parameter).Select(step => step.Node.Offset);

        internal void Forward(ReadOnlySpan<double> position, Span<double> workspace)
        {
            foreach (ref readonly var step in _steps.AsSpan())
            {
                step.Forward(position, workspace, workspace.Slice(step.Start, step.Node.Length));
            }
        }

        internal int Start(int value) => _offsets[value];

        /// <summary>Gets where the derivatives with respect to an expression start. Clear them, and then add to them.</summary>
        internal int DerivativeStart(int value) => _size + _offsets[value];

        internal void ClearDerivatives(Span<double> workspace) => workspace.Slice(_size, _size).Clear();

        /// <summary>Adds the derivatives with respect to the coordinates to the gradient.</summary>
        internal void Reverse(Span<double> workspace, Span<double> gradient)
        {
            var values = workspace[.._size];
            var derivatives = workspace.Slice(_size, _size);
            for (var i = _steps.Length - 1; i >= 0; i--)
            {
                ref readonly var step = ref _steps[i];
                if (step.Node.Operation == Operation.Parameter)
                {
                    // Step.Reverse would replace the derivatives that the model has already put there.
                    var target = gradient.Slice(step.Node.Offset, step.Node.Length);
                    PinnedPrimitives.Add(target, derivatives.Slice(step.Start, step.Node.Length), target);
                }
                else
                {
                    step.Reverse(values, derivatives, default);
                }
            }
        }
    }
}
