// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;

namespace Axiotypic.Values.Text.Json.Serialization;

internal static class JsonNumberValue
{
    // Creates the value, or throws a JsonException that does not repeat the rejected number.
    public static TValue Create<TValue, T>(T number)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        // A floating-point reader can return infinity on overflow. WriteNumberValue cannot write it back.
        return T.IsFinite(number) && TValue.TryFromValue(number, out var result)
            ? result
            : throw new JsonException($"Invalid {typeof(TValue).Name} value.");
    }

    // Gets the number to write, or throws if the value is a zero that Create would reject.
    public static T GetNumber<TValue, T>(TValue value)
        where T : INumberBase<T>
        where TValue : struct, IValue<TValue, T>
    {
        var number = TValue.ConvertTo(value);
        if (T.IsZero(number) && !TValue.TryFromValue(number, out _))
        {
            UninitializedValue.ThrowCannotWrite<TValue>();
        }

        return number;
    }
}
