// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>One column of a design matrix and the input encodings that produce it.</summary>
/// <remarks>
/// <para>
/// A column has one coefficient. Its <see cref="Index"/> locates that coefficient, while
/// <see cref="TermId"/> identifies the term that produced the column. A term such as a three-level
/// factor can span multiple columns.
/// </para>
/// Only a <see cref="DesignSchema"/> creates columns, so each one identifies the schema that it came from.
/// </remarks>
public sealed class DesignColumn
{
    internal DesignColumn(DesignSchema owner, int index, int termId, IReadOnlyList<ColumnComponent> components,
        string displayName) =>
        (Owner, Index, TermId, Components, DisplayName) = (owner, index, termId, components, displayName);

    internal DesignSchema Owner { get; }

    /// <summary>Gets the zero-based position of this column in the design and in the coefficients.</summary>
    public int Index { get; }
    /// <summary>Gets the <see cref="Term.Id"/> of the term that this column belongs to.</summary>
    public int TermId { get; }
    /// <summary>Gets the encoded inputs whose product gives this column: none for an intercept and two for an interaction.</summary>
    public IReadOnlyList<ColumnComponent> Components { get; }
    /// <summary>Gets the label of this column, such as the predictor and its level.</summary>
    public string DisplayName { get; }

    /// <summary>Returns <see cref="DisplayName"/>.</summary>
    public override string ToString() => DisplayName;
}
