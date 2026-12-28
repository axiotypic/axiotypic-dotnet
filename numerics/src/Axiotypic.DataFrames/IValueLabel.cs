// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// A label and its value, for code that does not know the type of the value.
/// </summary>
public interface IValueLabel
{
    /// <summary>Gets the boxed value.</summary>
    object? Value { get; }

    /// <summary>Gets the label.</summary>
    string Label { get; }
}
