// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Copies a sequence into a list whose array no other code can reach.
/// </summary>
internal static class ListCopy
{
    /// <summary>
    /// Copies <paramref name="items"/> into a new list.
    /// </summary>
    /// <remarks>
    /// The framework passes the array it fills to the source's <see cref="ICollection{T}.CopyTo"/>, and a LINQ query
    /// can pass it on to its own sources. Any of them could keep that array and change it later. Only types known not
    /// to do so fill the list directly. Others fill a temporary array, which is then copied. Enumerating them instead
    /// would also be safe, but is several times slower.
    /// </remarks>
    public static List<T> Create<T>(IEnumerable<T> items)
    {
        // The runtime copies every array, even one of a derived element type, such as a string[] read as objects.
        return items is T[] || FillsSafely<T>(items.GetType()) ? new(items) : new(items.ToArray());
    }

    // Compare exact types, because a subclass can implement CopyTo again. Leave out types that pass the array to a
    // collection they wrap, such as ReadOnlyCollection<T>.
    private static bool FillsSafely<T>(Type type)
    {
        return type == typeof(List<T>)
            || type == typeof(ReadOnlyValueCollection<T>)
            || type == typeof(ReadOnlyListCollection<T>)
            || type == typeof(ListCollection<T>)
            || type == typeof(ValueCollection<T>)
            || type == typeof(HashSet<T>);
    }
}
