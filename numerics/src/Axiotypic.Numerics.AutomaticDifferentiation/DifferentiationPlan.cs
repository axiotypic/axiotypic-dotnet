// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>An immutable schedule. Use separate workspaces for simultaneous evaluations.</summary>
public sealed class DifferentiationPlan<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly WorkspaceLayout _layout;

    internal DifferentiationPlan(WorkspaceLayout layout, int inputLength, int parameterLength)
    {
        _layout = layout;
        InputLength = inputLength;
        ParameterLength = parameterLength;
    }

    /// <summary>Number of input elements across all declared input slots.</summary>
    public int InputLength { get; }

    /// <summary>Number of parameter elements, counting a shared slot once.</summary>
    public int ParameterLength { get; }

    /// <summary>Required number of workspace elements for forward and reverse evaluation together.</summary>
    public int WorkspaceLength => _layout.Length;

    /// <summary>The matrix selected when the plan was compiled.</summary>
    public Variable Output => _layout.Output;

    /// <summary>Evaluates the plan and borrows the supplied buffers for subsequent reverse passes.</summary>
    /// <remarks>
    /// Keep inputs and parameters unchanged until the last reverse pass. Reusing the workspace
    /// invalidates the evaluation and all its views. Each buffer is a flat row-major sequence.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// A buffer has the wrong length, the workspace overlaps another buffer, or an input or parameter is not finite.
    /// </exception>
    /// <exception cref="OverflowException">An operation produced a nonfinite value.</exception>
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

        Evaluation<T>.RequireFinite(inputs, nameof(inputs));
        Evaluation<T>.RequireFinite(parameters, nameof(parameters));
        return new Evaluation<T>(_layout, inputs, parameters, workspace);
    }
}
