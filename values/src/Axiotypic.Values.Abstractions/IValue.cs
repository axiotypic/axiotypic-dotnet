// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Values;

/// <summary>
/// Defines a value that can be converted to a corresponding value of type <typeparamref name="T"/>
/// and may be convertible from some or all values of type <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <typeparam name="T">The underlying value type.</typeparam>
/// <remarks>
/// <para>
/// Require this interface in generic code that reads the underlying value, checks one or creates a wrapper. Code that
/// only parses, formats or compares a wrapper can require <see cref="IParsable{TSelf}"/>,
/// <see cref="ISpanParsable{TSelf}"/>, <see cref="ISpanFormattable"/> or <see cref="IEquatable{T}"/>, and then it
/// also accepts types that are not wrappers.
/// </para>
/// <para>
/// In C#, if a method requires this interface, <c>TSelf.Parse</c> and <c>TSelf.TryParse</c> call the parser for spans even
/// if the text is a <see langword="string"/>. To call the parser for strings, pass the text to a method that requires only
/// <see cref="IParsable{TSelf}"/>, such as <c>ValueParser.Parse</c>.
/// </para>
/// </remarks>
public interface IValue<TSelf, T>
    : IConvertibleTo<TSelf, T>,
        ITryConvertibleFrom<TSelf, T>,
        IEquatable<TSelf>,
        IEqualityOperators<TSelf, TSelf, bool>,
        ISpanSerializable<TSelf>
    where T : IEquatable<T>
    where TSelf : struct, IValue<TSelf, T>
{
    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is permitted as the
    /// underlying value of an instance of <typeparamref name="TSelf"/>.
    /// </summary>
    static abstract bool IsValidValue(T value);
}
