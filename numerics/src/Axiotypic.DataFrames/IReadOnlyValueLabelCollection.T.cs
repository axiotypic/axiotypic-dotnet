// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.DataFrames;

/// <summary>
/// A read-only collection of value-label pairs.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
public interface IReadOnlyValueLabelCollection<T> : IReadOnlyValueLabelCollection, IReadOnlyCollection<ValueLabel<T>>
    where T : IEquatable<T>
{
    /// <summary>
    /// Gets the label for the specified data value.
    /// </summary>
    string this[T data] { get; }

    /// <summary>Tries to find the label for <paramref name="value"/>.</summary>
    bool TryGetLabel(T value, out string label);

    /// <summary>
    /// Returns <see langword="true"/> and the registered value if <paramref name="label"/> is found.
    /// Otherwise returns <see langword="false"/> and sets <paramref name="value"/> to the default of
    /// <typeparamref name="T"/>, which is <see langword="null"/> for a reference type.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    bool TryGetValue(string label, [MaybeNullWhen(false)] out T value);
}
