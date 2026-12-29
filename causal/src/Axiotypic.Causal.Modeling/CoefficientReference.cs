// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The reference for a predictor in the fitted encoding.</summary>
public sealed class CoefficientReference
{
    internal CoefficientReference(DagVariable variable, object? value, string description)
    {
        Variable = variable;
        Value = value;
        Description = description;
    }

    /// <summary>Gets the graph variable represented by the predictor.</summary>
    public DagVariable Variable { get; }

    /// <summary>Gets the numeric center or categorical key, or null when no single level is the reference.</summary>
    public object? Value { get; }

    /// <summary>Gets how to interpret the zero of the encoded input.</summary>
    /// <remarks>Long names and keys are shortened and control characters escaped.
    /// The original key stays in <see cref="Value"/>.</remarks>
    public string Description { get; }
}
