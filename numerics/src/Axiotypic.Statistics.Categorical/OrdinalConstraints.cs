// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Which cumulative logits share slopes, and where to require ordered probabilities.</summary>
public sealed class OrdinalConstraints
{
    private readonly int[] _columns;

    private OrdinalConstraints(DesignMatrix? domain, int[] columns)
    {
        Domain = domain;
        _columns = columns;
    }

    /// <summary>Gets the proportional odds model. Every cut uses the same slopes.</summary>
    public static OrdinalConstraints Proportional { get; } = new(null, []);

    /// <summary>Gets the additional allowed rows, or null for unrestricted proportional odds prediction.</summary>
    public DesignMatrix? Domain { get; }

    /// <summary>Gets the zero-based design columns with a separate slope at each cut.</summary>
    public ReadOnlySpan<int> Columns => _columns;

    /// <summary>Allows the selected predictors to vary by cut. Copies the column list and retains the immutable design.</summary>
    /// <remarks>The prediction domain is the finite set of training and supplied rows, encoded by the training schema.
    /// The fit must have strictly increasing logits throughout this set.</remarks>
    /// <exception cref="ArgumentException">The design has missing values, the list is empty or a column is
    /// repeated, outside the design or the intercept.</exception>
    public static OrdinalConstraints Nonparallel(DesignMatrix domain, ReadOnlySpan<int> columns)
    {
        ArgumentNullException.ThrowIfNull(domain);
        if (domain.Missing.Count != 0)
            throw new ArgumentException("Supply complete prediction rows.", nameof(domain));
        var first = CategoryDesign.FirstSlope(domain);
        var seen = new HashSet<int>();
        foreach (var column in columns)
            if (column < first || column >= domain.ColumnCount || !seen.Add(column))
                throw new ArgumentException("Supply distinct slope columns.", nameof(columns));
        if (columns.IsEmpty)
            throw new ArgumentException("Select at least one slope.", nameof(columns));
        return new OrdinalConstraints(domain, columns.ToArray());
    }
}
