// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The reference for a treatment interaction in the fitted encoding.</summary>
public sealed class CoefficientReference
{
    internal CoefficientReference(Variable variable, object? value, string description)
    {
        Variable = variable;
        Value = value;
        Description = description;
    }

    /// <summary>Gets the other variable in the interaction.</summary>
    public Variable Variable { get; }

    /// <summary>Gets the numeric center or categorical key, or null when no single level is the reference.</summary>
    public object? Value { get; }

    /// <summary>Gets how to interpret the zero of the encoded input.</summary>
    public string Description { get; }
}
