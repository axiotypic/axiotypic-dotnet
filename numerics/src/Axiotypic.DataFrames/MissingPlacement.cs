// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Where to put missing keys, independently of the sort direction.</summary>
public enum MissingPlacement
{
    /// <summary>Before every present key.</summary>
    First,
    /// <summary>After every present key.</summary>
    Last,
}
