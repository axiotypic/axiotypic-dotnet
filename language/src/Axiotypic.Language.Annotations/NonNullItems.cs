// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.Language.Annotations;

internal static class NonNullItems
{
    /// <summary>
    /// Returns <paramref name="value"/>, or an empty collection for <see langword="null"/>. The JSON serializer does
    /// not check the items of a collection for null.
    /// </summary>
    /// <exception cref="ArgumentException">An item is <see langword="null"/>.</exception>
    public static ReadOnlyValueCollection<T> OrEmpty<T>(ReadOnlyValueCollection<T>? value)
        where T : class
    {
        if (value is null)
        {
            return [];
        }

        foreach (var item in value)
        {
            ThrowIfNull(item, nameof(value));
        }

        return value;
    }

    public static void ThrowIfNull<T>(T item, string? paramName)
    {
        if (item is null)
        {
            throw new ArgumentException("The collection cannot contain null.", paramName);
        }
    }
}
