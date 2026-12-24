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
public sealed class ValueCollection<T>
    : ListCollection<T>,
      IEquatable<ValueCollection<T>>
{
    /// <summary>
    /// An empty <see cref="ValueCollection{T}"/> that every caller shares and that rejects changes.
    /// </summary>
    public static new readonly ValueCollection<T> Empty = new([], isReadOnly: true);

    private ValueCollection(List<T> collection, bool isReadOnly) : base(collection, isReadOnly)
    {
    }

    /// <summary>
    /// Initializes a new, empty <see cref="ValueCollection{T}"/>.
    /// </summary>
    public ValueCollection()
    {
    }

    /// <summary>
    /// Initializes a new <see cref="ValueCollection{T}"/> containing the elements of <paramref name="list"/>.
    /// </summary>
    public ValueCollection(IEnumerable<T> list) : base(list ?? throw new ArgumentNullException(nameof(list)))
    {
    }

    /// <inheritdoc/>
    public bool Equals(ValueCollection<T>? other)
    {
        return ReferenceEquals(this, other) || (other is not null && ReadOnlyValueCollection.ContentEquals(AsSpan(), other.AsSpan()));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ValueCollection<T>);
    }

    /// <summary>
    /// Indicates whether the two collections contain the same sequence of elements.
    /// </summary>
    public static bool operator ==(ValueCollection<T>? left, ValueCollection<T>? right)
    {
        return left?.Equals(right) ?? right is null;
    }

    /// <summary>
    /// Indicates whether the two collections do not contain the same sequence of elements.
    /// </summary>
    public static bool operator !=(ValueCollection<T>? left, ValueCollection<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return ReadOnlyValueCollection.ContentHashCode(AsSpan());
    }
}
