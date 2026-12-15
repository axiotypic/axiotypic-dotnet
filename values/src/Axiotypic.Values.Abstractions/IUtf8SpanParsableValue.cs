// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be read from a span of bytes
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Required for static interface methods")]
public interface IUtf8SpanParsableValue<TSelf, T> : IValue<TSelf, T>, IUtf8SpanParsable<TSelf>
    where T : IEquatable<T>, IUtf8SpanParsable<T>
    where TSelf : struct, IUtf8SpanParsableValue<TSelf, T>
{
    /// <inheritdoc/>
    static new TSelf Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
    {
        return TSelf.FromValue(T.Parse(utf8Text, provider));
    }

    /// <inheritdoc/>
    static new bool TryParse(
        ReadOnlySpan<byte> utf8Text,
        IFormatProvider? provider,
        out TSelf result)
    {
        if (T.TryParse(utf8Text, provider, out var valueResult) && TSelf.TryFromValue(valueResult, out result))
        {
            return true;
        }

        result = default;
        return false;
    }
}
