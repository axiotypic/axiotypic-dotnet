// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>A single attempt with a validated value or an explicit missing reason.</summary>
/// <remarks>Each observation has reference identity. Two attempts may have identical contents.</remarks>
public sealed class Observation<T> where T : notnull
{
    private readonly T? value;

    internal Observation(VariableDefinition<T> definition, ObservationContext context, T value)
    {
        Definition = definition;
        Context = context;
        this.value = value;
    }

    internal Observation(VariableDefinition<T> definition, ObservationContext context, MissingReason reason)
    {
        Definition = definition;
        Context = context;
        Reason = reason;
    }

    /// <summary>The resolved variable and exact revision.</summary>
    public VariableDefinition<T> Definition { get; }

    /// <summary>The case and its associated context.</summary>
    public ObservationContext Context { get; }

    /// <summary>Whether a result was obtained. Zero and false can be present values.</summary>
    public bool HasValue => Reason is null;

    /// <summary>The value in the variable's declared representation.</summary>
    /// <exception cref="InvalidOperationException">The result is missing.</exception>
    public T Value => HasValue ? value! : throw new InvalidOperationException("The observation has no value.");

    /// <summary>The reason for absence, or null when a value is present.</summary>
    public MissingReason? Reason { get; }

    /// <summary>Returns true and the stored value for a present result.</summary>
    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = this.value;
        return HasValue;
    }
}
