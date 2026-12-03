// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Provides the number of characters required to format a value when given a span format specifier.
/// </summary>
public interface ISpanFormattableCharCountProvider : IFormattableCharCountProvider
{
    /// <summary>
    /// Returns the number of characters required to format the value using the given span format and format provider.
    /// </summary>
    int GetCharCount(ReadOnlySpan<char> format, IFormatProvider? provider);
}

/// <summary>
/// Obsolete alias for <see cref="ISpanFormattableCharCountProvider"/>.
/// </summary>
[Obsolete("Renamed to " + nameof(ISpanFormattableCharCountProvider) + ". This alias will be removed in a future release.")]
public interface ISpanFormatableCharCountProvider : ISpanFormattableCharCountProvider
{
}
