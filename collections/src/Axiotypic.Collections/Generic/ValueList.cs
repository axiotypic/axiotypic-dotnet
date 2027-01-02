// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// A mutable <see cref="ListCollection{T}"/> that defines equality based on its sequence of elements.
/// </summary>
/// <typeparam name="T">The type of element stored in the collection.</typeparam>
/// <remarks>
/// <c>==</c> compares contents, as <c>Equals</c> does.
/// These and <c>GetHashCode</c> throw <see cref="InsufficientExecutionStackException"/> if collections are nested too
/// deeply for the stack.
/// </remarks>
public sealed class ValueList<T>
    : ListCollection<T>,
      IEquatable<ValueList<T>>
{
    /// <summary>
    /// Initializes a new, empty <see cref="ValueList{T}"/>.
    /// </summary>
    public ValueList()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="ValueList{T}"/> containing the elements of <paramref name="list"/>.
    /// </summary>
    public ValueList(IEnumerable<T> list) : base(list ?? throw new ArgumentNullException(nameof(list)))
    {
    }

    /// <inheritdoc/>
    public bool Equals(ValueList<T>? other)
    {
        return ReferenceEquals(this, other) || (other is not null && ReadOnlyValueList.ContentEquals(AsSpan(), other.AsSpan()));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ValueList<T>);
    }

    /// <summary>
    /// Indicates whether the two collections contain the same sequence of elements.
    /// </summary>
    public static bool operator ==(ValueList<T>? left, ValueList<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two collections do not contain the same sequence of elements.
    /// </summary>
    public static bool operator !=(ValueList<T>? left, ValueList<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return ReadOnlyValueList.ContentHashCode(AsSpan());
    }
}
