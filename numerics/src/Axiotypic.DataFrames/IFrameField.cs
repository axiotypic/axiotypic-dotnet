// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A named field that a frame must supply.</summary>
public interface IFrameField
{
    /// <summary>Gets the exact, case-sensitive column name.</summary>
    string Name { get; }

    /// <summary>Gets the required series element type.</summary>
    Type ItemType { get; }
}
