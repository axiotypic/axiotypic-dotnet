// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

internal static class JsonNumberValue
{
    // Creates the value, or throws a JsonException that does not repeat the rejected number.
    public static TValue Create<TValue, T>(T number)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TValue.TryFromValue(number, out var result)
            ? result
            : throw new JsonException($"Invalid {typeof(TValue).Name} value.");
    }
}
