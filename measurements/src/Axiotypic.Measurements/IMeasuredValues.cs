// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Measurements;

/// <summary>Indexed stored values for one definition, with absence distinct from every valid value.</summary>
/// <remarks>Keep the count, definition and row order stable while a consumer reads the values.</remarks>
public interface IMeasuredValues<T> where T : notnull
{
    /// <summary>The definition, including the storage unit and codebook when applicable.</summary>
    VariableDefinition<T> Definition { get; }

    /// <summary>The nonnegative number of source rows, including missing results.</summary>
    int Count { get; }

    /// <summary>Gets the stored value of an existing row. Returns false for a missing result.</summary>
    bool TryGetValue(int index, [MaybeNullWhen(false)] out T value);
}
