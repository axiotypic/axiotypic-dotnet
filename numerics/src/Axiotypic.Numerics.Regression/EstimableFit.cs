// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>A fit of a design in which some columns can be combinations of others.</summary>
/// <remarks>
/// Many sets of coefficients then fit the data equally well, so this type has no coefficients. It estimates the
/// contrasts to which all those sets give the same value, and refuses the others.
/// </remarks>
public sealed class EstimableFit
{
    // An estimable contrast has the same estimate and standard error in a fit of the independent columns alone.
    private readonly RegressionFit _fit;
    private readonly int[] _kept;

    private EstimableFit(DesignRank rank, int[] kept, RegressionFit fit) => (DesignRank, _kept, _fit) = (rank, kept, fit);

    /// <summary>Gets the rank of the design, the columns that are combinations of others, and the tolerance.</summary>
    /// <remarks>
    /// Its <see cref="DesignRank.AreEstimable"/> says which contrasts the data can estimate. A Gaussian fit also needs
    /// more rows than <see cref="DesignRank.Rank"/>.
    /// </remarks>
    public DesignRank DesignRank { get; }

    /// <summary>Estimates linear functions with their full covariance, excluding fixed offsets.</summary>
    /// <param name="contrast">A contrast from the schema of the design.</param>
    /// <exception cref="ArgumentException">
    /// The data cannot estimate a row of the contrast, and the message gives its label. Or the contrast belongs to a
    /// different schema.
    /// </exception>
    /// <exception cref="InvalidOperationException">A Gaussian fit has no residual degrees of freedom.</exception>
    /// <exception cref="OverflowException">The weights are too large for the range of a double.</exception>
    public ContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        return _fit.Estimate(Reduce(contrast, nameof(contrast)), contrast);
    }

    /// <summary>Tests independent linear restrictions with an F or chi-squared reference distribution.</summary>
    /// <param name="hypothesis">Restrictions on coefficients from the schema of the design.</param>
    /// <exception cref="ArgumentException">
    /// The data cannot estimate one of the restrictions, and the message gives its label. Or a restriction has only
    /// zero weights, or the restrictions depend on each other or belong to a different schema.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A Gaussian fit has no residual degrees of freedom, or fits the data exactly.
    /// </exception>
    /// <exception cref="OverflowException">The weights are too large for the range of a double.</exception>
    public WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        return _fit.WaldTest(Reduce(hypothesis.Contrast, nameof(hypothesis)).EqualTo(hypothesis.Target));
    }

    internal static FitResult<EstimableFit> Create(RegressionSpec spec, double tolerance)
    {
        var rank = DesignRank.Create(spec.Design, tolerance);
        int[] kept = [.. Enumerable.Range(0, spec.Design.ColumnCount).Except(rank.AliasedColumns.Select(column => column.Index))];
        return kept.Length == 0 ? new RankDeficient()
            : GeneralizedLinearModel.Fit(Reduce(spec, kept)).Then<EstimableFit>(fit => new EstimableFit(rank, kept, fit));
    }

    // Leaves out the entries of the other columns, which the kept ones imply.
    private Contrast Reduce(Contrast contrast, string parameter)
    {
        if (contrast.Schema != DesignRank.Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", parameter);
        }

        var estimable = DesignRank.AreEstimable(contrast);
        if (estimable.Contains(false))
        {
            var refused = string.Join("', '", contrast.Labels.Where((_, row) => !estimable[row]));
            throw new ArgumentException($"The data cannot estimate '{refused}', because some columns are all zeros or " +
                "combinations of others. DesignRank.AliasedColumns lists them.", parameter);
        }

        return contrast.SelectColumns(_fit.Schema, _kept);
    }

    private static RegressionSpec Reduce(RegressionSpec spec, int[] kept)
    {
        var design = spec.Design;
        if (kept.Length == design.ColumnCount)
        {
            return spec;
        }

        // The solvers treat an intercept in their own way. The other columns are already encoded, so they need no input
        // of their own. No caller sees the names, but they must differ from those of the response, the trials and the
        // offset. Each one contains all three and a number, so it is longer than any of them.
        var intercept = design.Schema.Terms[0].Kind == TermKind.Intercept;
        var prefix = $"{spec.Response.Name}{(spec.Response as BinomialResponse)?.TrialsName}{spec.Offset?.Name}";
        var inputs = new DesignInput[intercept ? kept.Length - 1 : kept.Length];
        var terms = new List<(int Left, int Right)>(inputs.Length);
        for (var j = 0; j < inputs.Length; j++)
        {
            inputs[j] = new ContinuousInput<double>($"{prefix}{j}", [], default, default);
            terms.Add((j, -1));
        }

        var values = new double[checked(design.RowCount * kept.Length)];
        for (var i = 0; i < design.RowCount; i++)
        {
            var row = design.RowSpan(i);
            for (var j = 0; j < kept.Length; j++)
            {
                values[(i * kept.Length) + j] = row[kept[j]];
            }
        }

        var schema = new DesignSchema(inputs, intercept, terms);
        return new RegressionSpec(new DesignMatrix(schema, design.RowCount, values, []), spec.Response, spec.Link, spec.Offset);
    }
}
