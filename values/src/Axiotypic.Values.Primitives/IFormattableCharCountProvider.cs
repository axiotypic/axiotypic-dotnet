// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
