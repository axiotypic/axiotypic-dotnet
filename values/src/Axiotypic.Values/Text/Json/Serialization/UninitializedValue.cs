// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values.Text.Json.Serialization;

// Lets a converter refuse to write a default value that it could not read back.
internal static class UninitializedValue
{
    // An invalid operation, as for a wrapper that sets RejectDefault.
    [DoesNotReturn]
    public static void ThrowCannotWrite<TValue>()
    {
        throw new InvalidOperationException(
            $"Cannot write an uninitialized {typeof(TValue).Name} to JSON, because it could not be read back. Use a nullable type for a missing value.");
    }
}
