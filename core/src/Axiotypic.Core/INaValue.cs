// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

/// <summary>
/// A value that can be missing. Each implementation defines which values count as missing.
/// </summary>
public interface INaValue
{
    /// <summary>
    /// Gets whether a value is available.
    /// </summary>
    bool HasValue { get; }

    /// <summary>
    /// Gets whether the value is missing.
    /// </summary>
    bool IsNa { get; }

    /// <summary>
    /// Gets the available value.
    /// </summary>
    /// <exception cref="NaValueException">The value is missing.</exception>
    object Value { get; }
}
