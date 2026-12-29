// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Which row to keep for each distinct key.</summary>
public enum DuplicateRetention
{
    /// <summary>Keep the first input row for each key.</summary>
    First,
    /// <summary>Keep the last input row for each key.</summary>
    Last,
}
