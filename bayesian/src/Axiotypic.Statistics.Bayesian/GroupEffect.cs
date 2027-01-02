// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Group-specific changes to one set of regression coefficients, applied to the specified rows.</summary>
/// <remarks>
/// For example, a school can have an intercept and slope that differ from the population line. If those
/// differences are a and b, each row for that school adds a + b x to the linear predictor at input x.
/// Rows from the same school share these differences.
/// </remarks>
public sealed partial class GroupEffect
{
    private readonly Expr[] _standard;
    private readonly Expr[] _scales;
    private readonly CholeskyExpr? _factor;

    internal GroupEffect(VaryingBlock block, DesignMatrix design, GroupIndex groups, IReadOnlyList<Expr> effects,
        Expr[] standard, Expr[] scales, CholeskyExpr? factor)
    {
        Block = block;
        Design = design;
        Groups = groups;
        Effects = effects;
        _standard = standard;
        _scales = scales;
        _factor = factor;
        Expr? sum = null;
        for (var j = 0; j < effects.Count; j++)
        {
            var term = Functions.ByRow(groups, effects[j]);
            if (design.Schema.Terms[j].Kind != TermKind.Intercept)
            {
                term *= Functions.DesignColumn(design, design.Schema.Columns[j]);
            }

            sum = sum is null ? term : sum + term;
        }

        Contribution = sum!;
    }

    private bool IsMapped { get; init; }

    /// <summary>Gets one vector z of standard normal values per local column, with one value for each fitted group.</summary>
    /// <remarks>In each draw, the effects of a group are T z, where <see cref="Factor"/> gives the matrix T.</remarks>
    internal ReadOnlySpan<Expr> Standard => _standard;

    /// <summary>Gets the original block including the fitted local schema.</summary>
    public VaryingBlock Block { get; }
    /// <summary>Gets the local design for these rows.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the group of each row.</summary>
    public GroupIndex Groups { get; }
    /// <summary>Gets one vector of group deviations per local column.</summary>
    public IReadOnlyList<Expr> Effects { get; }
    /// <summary>Gets the contribution to the linear predictor in row order.</summary>
    public Expr Contribution { get; }

    /// <summary>Gets an entry of the lower-triangular matrix T = diag(scale) L, or null for one that is always zero.</summary>
    /// <remarks>The product of T and its transpose is the covariance of the effects of one group.</remarks>
    internal Expr? Factor(int row, int column) =>
        _factor is not null && column <= row ? _scales[row] * _factor[row, column]
        : row == column ? _scales[row]
        : null;

    /// <summary>Conditions on fitted groups for new rows. Use the local training schema and the fitted key lookup.</summary>
    /// <exception cref="ArgumentException">
    /// The design has another schema than the fitted local design, or the groups do not map each row to a fitted group.
    /// </exception>
    public GroupEffect ForRows(DesignMatrix design, GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(groups);
        CheckSchema(design);
        if (groups.RowCount != design.RowCount || !Block.Groups.SharesLevels(groups))
        {
            throw new ArgumentException("Supply one group per prediction row, mapped to the fitted groups.", nameof(groups));
        }

        groups.ValidateRows(design);
        // An intercept-only design and its membership can both stay unchanged on new population rows.
        return new GroupEffect(Block, design, groups, Effects, _standard, _scales, _factor) { IsMapped = true };
    }

    private void CheckSchema(DesignMatrix design)
    {
        if (design.Schema != Block.Design.Schema)
        {
            throw new ArgumentException("Use the schema of the fitted local design.", nameof(design));
        }
    }

    private void CheckSharedColumns(DesignMatrix rows, string parameter)
    {
        foreach (var input in Design.Schema.Inputs)
        {
            if (!rows.Schema.Inputs.Any(x => x.Name == input.Name))
            {
                continue;
            }

            var local = Design.Schema.Term(input.Name).ColumnIndices[0];
            var shared = rows.Schema.Term(input.Name).ColumnIndices[0];
            for (var i = 0; i < rows.RowCount; i++)
            {
                if (Design[i, local] != rows[i, shared])
                {
                    throw new ArgumentException($"Inconsistent prediction rows for '{input.Name}' at row {i}.", parameter);
                }
            }
        }
    }

    internal static Expr Combine(RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, bool training, string parameter)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (varying.Length == 0 || varying.Length != spec.Varying.Count)
        {
            throw new ArgumentException("Supply one contribution per varying block.", parameter);
        }

        Expr? sum = null;
        for (var i = 0; i < varying.Length; i++)
        {
            var effect = varying[i];
            var block = spec.Varying[i];
            if (effect is null || effect.Block != block || effect.Contribution.Owner != coefficients.Values.Owner ||
                effect.Design.RowCount != rows.RowCount ||
                (training && (effect.Design != block.Design || effect.Groups != block.Groups)))
            {
                throw new ArgumentException($"Mismatched model, block or rows at position {i}.", parameter);
            }

            if (!training)
            {
                if (rows != spec.Design && !effect.IsMapped)
                {
                    throw new ArgumentException("Map group effects to the prediction rows with ForRows.", parameter);
                }

                effect.Groups.ValidateRows(rows, parameter);
                effect.CheckSharedColumns(rows, parameter);
                for (var j = 0; j < i; j++)
                {
                    var other = varying[j];
                    if (effect.Groups.Name == other.Groups.Name && !effect.Groups.Codes.SequenceEqual(other.Groups.Codes))
                    {
                        throw new ArgumentException("Supply the same row membership for each use of a grouping.", parameter);
                    }

                    effect.Groups.ValidateRows(other.Design, parameter);
                    other.Groups.ValidateRows(effect.Design, parameter);
                    effect.CheckSharedColumns(other.Design, parameter);
                }
            }

            sum = sum is null ? effect.Contribution : sum + effect.Contribution;
        }

        return sum!;
    }
}
