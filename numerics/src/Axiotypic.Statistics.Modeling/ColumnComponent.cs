// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>Identifies a column of an encoded input before any interaction.</summary>
/// <remarks>
/// For example, a treatment-coded factor with three levels produces two columns. Their coding
/// positions are 0 and 1, regardless of where the factor appears in the complete design.
/// </remarks>
public sealed record ColumnComponent
{
    internal ColumnComponent(DesignInput input, int codingColumn) => (Input, CodingColumn) = (input, codingColumn);

    /// <summary>Gets the source predictor.</summary>
    public DesignInput Input { get; }
    /// <summary>Gets the zero-based column within the encoding of <see cref="Input"/>.</summary>
    public int CodingColumn { get; }
}
