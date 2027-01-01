// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values;

internal static class ValueFactory
{
    // FromValue always names its own parameter, "value". Constructors must name the caller's argument.
    public static TValue Create<TValue, T>(T value, string paramName)
        where T : IEquatable<T>
        where TValue : struct, IValue<TValue, T>
    {
        return TValue.TryFromValue(value, out var result)
            ? result
            : throw new ArgumentOutOfRangeException(paramName, $"Invalid {typeof(TValue).Name} value.");
    }
}
