// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Values;

/// <summary>
/// Indicates that an <see cref="IValue{TSelf, T}"/> type can be read from a span of characters.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
/// <remarks>
/// The methods here hide those of <see cref="ISpanParsable{TSelf}"/> and do not implement them, so a type must supply
/// its own. The value generator supplies these methods when the struct has a value attribute and implements the
/// interface that the attribute needs, such as <see cref="EquatableValueAttribute"/> and
/// <see cref="IEquatableValue{TSelf, T}"/>.
/// </remarks>
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Required for static interface methods")]
public interface ISpanParsableValue<TSelf, T> : IParsableValue<TSelf, T>, ISpanParsable<TSelf>
    where T : IEquatable<T>, ISpanParsable<T>
    where TSelf : struct, ISpanParsableValue<TSelf, T>
{
    /// <inheritdoc/>
    static new TSelf Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TSelf.FromValue(T.Parse(s, provider));
    }

    /// <inheritdoc/>
    static new bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TSelf result)
    {
        if (T.TryParse(s, provider, out var valueResult) && TSelf.TryFromValue(valueResult, out result))
        {
            return true;
        }

        result = default;
        return false;
    }
}
