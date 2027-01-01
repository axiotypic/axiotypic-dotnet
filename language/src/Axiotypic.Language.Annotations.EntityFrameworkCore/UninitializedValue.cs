// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

// Lets a converter refuse to store a default value, whose text it could not read back.
internal static class UninitializedValue
{
    public static void ThrowIfDefault<T>(T value)
        where T : struct, IEquatable<T>
    {
        if (value.Equals(default))
        {
            throw new InvalidOperationException(
                $"Cannot store an uninitialized {typeof(T).Name}, because it could not be read back. Use a nullable property for a missing value.");
        }
    }
}
