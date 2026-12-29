// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Which inputs may repeat a present join key, including keys absent from the other input.</summary>
public enum JoinRelationship
{
    /// <summary>Both inputs have unique keys.</summary>
    OneToOne,
    /// <summary>Only the left input may repeat keys.</summary>
    ManyToOne,
    /// <summary>Only the right input may repeat keys.</summary>
    OneToMany,
    /// <summary>Both inputs may repeat keys. Each matching pair contributes one row.</summary>
    ManyToMany,
}
