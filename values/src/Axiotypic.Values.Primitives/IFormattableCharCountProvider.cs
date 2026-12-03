// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

/// <summary>
/// Provides the number of characters required to format a value as a string.
/// </summary>
public interface IFormattableCharCountProvider
{
    /// <summary>
    /// Returns the number of characters required to format the value using the given format and format provider.
    /// </summary>
    int GetCharCount(string? format, IFormatProvider? formatProvider);
}

/// <summary>
/// Obsolete alias for <see cref="IFormattableCharCountProvider"/>.
/// </summary>
[Obsolete("Renamed to " + nameof(IFormattableCharCountProvider) + ". This alias will be removed in a future release.")]
public interface IFormatableCharCountProvider : IFormattableCharCountProvider
{
}
