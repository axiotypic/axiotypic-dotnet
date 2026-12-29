// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling;

/// <summary>A term and its zero-based column assignment within one schema.</summary>
/// <remarks>
/// <para>
/// A main effect represents one predictor. An interaction represents products of the encoded columns
/// of two predictors. A term can therefore account for several coefficients. Use
/// <see cref="Contrast.ForTerm"/> to select them together.
/// </para>
/// Only a <see cref="DesignSchema"/> creates terms, so each one identifies the schema that it came from.
/// </remarks>
public sealed class Term
{
    internal Term(DesignSchema owner, int id, TermKind kind, IReadOnlyList<DesignInput> inputs,
        IReadOnlyList<int> columnIndices) =>
        (Owner, Id, Kind, Inputs, ColumnIndices) = (owner, id, kind, inputs, columnIndices);

    internal DesignSchema Owner { get; }

    /// <summary>Gets the position of this term in <see cref="DesignSchema.Terms"/>.</summary>
    public int Id { get; }
    /// <summary>Gets the role of this term.</summary>
    public TermKind Kind { get; }
    /// <summary>Gets the predictor name, or both names joined by a colon for an interaction.</summary>
    /// <remarks>
    /// Each call joins the names of an interaction again. Many interactions can share one long name, so a schema that kept
    /// the text of each would need far more memory than its file.
    /// </remarks>
    public string Name => Inputs.Count switch
    {
        0 => "Intercept",
        1 => Inputs[0].Name,
        _ => $"{Inputs[0].Name}:{Inputs[1].Name}",
    };

    /// <summary>Gets the source predictors: none for an intercept and two for an interaction.</summary>
    public IReadOnlyList<DesignInput> Inputs { get; }
    /// <summary>Gets the columns of this term in the design.</summary>
    public IReadOnlyList<int> ColumnIndices { get; }

    /// <summary>Returns <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}
