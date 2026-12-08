// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A collection of data labels.
/// </summary>
/// <typeparam name="T">The type of data associated with labels in the collection.</typeparam>
public interface IValueLabelCollection<T> : IReadOnlyValueLabelCollection<T>, ICollection<ValueLabel<T>>
    where T : IEquatable<T>
{
    /// <summary>
    /// Gets or sets the label for the specified data.
    /// </summary>
    new string this[T data] { get; set; }

    /// <summary>
    /// Adds a label for the specified data.
    /// </summary>
    void Add(T value, string label);
}
