// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Scale priors in local column order and an optional joint correlation prior.</summary>
/// <remarks>
/// A scale is the standard deviation of the group effects. Its prior can be any continuous distribution that gives only
/// positive values, such as <see cref="HalfNormal"/>, <see cref="LogNormal"/> or a <see cref="CustomDistribution"/>.
/// </remarks>
public sealed class GaussianGroupPrior
{
    private GaussianGroupPrior(RealDistribution[] scales, CorrelationPrior? correlation)
    {
        ArgumentNullException.ThrowIfNull(scales);
        if (scales.Length == 0 || Array.Exists(scales, scale => scale is null))
        {
            throw new ArgumentException("Supply one prior per group scale.", nameof(scales));
        }

        if (Array.Exists(scales, scale => scale.Support == Support.Real))
        {
            throw new ArgumentException("A group scale needs a prior that gives only positive values.", nameof(scales));
        }

        Scales = Array.AsReadOnly(scales.ToArray());
        Correlation = correlation;
    }

    /// <summary>Gets the priors in local column order.</summary>
    public IReadOnlyList<RealDistribution> Scales { get; }
    /// <summary>Gets the correlation prior, or null for independent deviations.</summary>
    public CorrelationPrior? Correlation { get; }

    /// <summary>Specifies conditionally independent deviations.</summary>
    /// <exception cref="ArgumentException">A prior is missing, or can give a value that is not positive.</exception>
    public static GaussianGroupPrior Diagonal(params RealDistribution[] scales) => new(scales, null);

    /// <summary>Specifies one correlation matrix shared across all groups.</summary>
    /// <exception cref="ArgumentException">A prior is missing, or can give a value that is not positive.</exception>
    public static GaussianGroupPrior Correlated(RealDistribution[] scales, CorrelationPrior correlation)
    {
        ArgumentNullException.ThrowIfNull(correlation);
        return new GaussianGroupPrior(scales, correlation);
    }
}

/// <summary>Deviations for a single bound block, evaluated on designated rows.</summary>
public sealed partial class GroupEffect
{
    private readonly Expr[] _scales;
    private readonly CholeskyExpr? _factor;

    internal GroupEffect(VaryingBlock block, DesignMatrix design, GroupIndex groups, IReadOnlyList<Expr> effects,
        Expr[] scales, CholeskyExpr? factor)
    {
        Block = block;
        Design = design;
        Groups = groups;
        Effects = effects;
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

    /// <summary>Conditions on fitted groups for new rows. Use the local training schema and the fitted key lookup.</summary>
    public GroupEffect ForRows(DesignMatrix design, GroupIndex groups)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(groups);
        if (design.Schema != Block.Design.Schema || groups.RowCount != design.RowCount || !Block.Groups.SharesLevels(groups))
        {
            throw new ArgumentException("Use the fitted local schema and one mapped group per prediction row.");
        }

        groups.ValidateRows(design);
        // An intercept-only design and its membership can both stay unchanged on new population rows.
        return new GroupEffect(Block, design, groups, Effects, _scales, _factor) { IsMapped = true };
    }

    private void CheckSharedColumns(DesignMatrix rows)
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
                    throw new ArgumentException($"Inconsistent prediction rows for '{input.Name}' at row {i}.", nameof(rows));
                }
            }
        }
    }

    internal static Expr Combine(RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, bool training)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (varying.Length == 0 || varying.Length != spec.Varying.Count)
        {
            throw new ArgumentException("Supply one contribution per varying block.", nameof(varying));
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
                throw new ArgumentException($"Mismatched model, block or rows at position {i}.", nameof(varying));
            }

            if (!training)
            {
                if (rows != spec.Design && !effect.IsMapped)
                {
                    throw new ArgumentException("Map group effects to the prediction rows with ForRows.", nameof(varying));
                }

                effect.Groups.ValidateRows(rows);
                effect.CheckSharedColumns(rows);
                for (var j = 0; j < i; j++)
                {
                    var other = varying[j];
                    if (effect.Groups.Name == other.Groups.Name && !effect.Groups.Codes.SequenceEqual(other.Groups.Codes))
                    {
                        throw new ArgumentException("Supply the same row membership for each use of a grouping.", nameof(varying));
                    }

                    effect.Groups.ValidateRows(other.Design);
                    other.Groups.ValidateRows(effect.Design);
                    effect.CheckSharedColumns(other.Design);
                }
            }

            sum = sum is null ? effect.Contribution : sum + effect.Contribution;
        }

        return sum!;
    }
}

public sealed partial class Model
{
    /// <summary>Declares non-centered Gaussian deviations for one block with one estimated scale per column.</summary>
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(prior);
        var design = block.Design;
        var q = design.ColumnCount;
        if (q != prior.Scales.Count || (prior.Correlation is not null) != (q > 1 && block.Covariance == Covariance.Unstructured))
        {
            throw new ArgumentException("Match the scale count and covariance of the varying block.", nameof(prior));
        }

        if (design.Missing.Count != 0)
        {
            throw new ArgumentException("Supply a complete local design.", nameof(block));
        }

        // Preflight every prior and name before appending any node to the graph.
        foreach (var scale in prior.Scales)
        {
            CheckInputs(scale, 1, nameof(prior));
        }

        var paths = new string[q];
        var firstSlope = design.Schema.Terms[0].Kind == TermKind.Intercept ? 1 : 0;
        for (var i = 0; i < q; i++)
        {
            var label = i < firstSlope ? "intercept" : q - firstSlope == 1 ? "slope" : $"slope{i - firstSlope + 1}";
            paths[i] = $"{name}.{label}";
            CheckAvailable($"{paths[i]}.scale");
            CheckAvailable($"{paths[i]}.z");
            CheckAvailable($"{paths[i]}.effect");
        }

        var dimension = Dimension.ForGroups(block.Groups);
        var scales = new Expr[q];
        var standard = new Expr[q];
        var effects = new Expr[q];
        CorrelationExpr? omega = null;
        if (prior.Correlation is { } correlation)
        {
            CheckCorrelation($"{name}.correlation", q);
            for (var i = 0; i < q; i++)
            {
                scales[i] = Parameter($"{paths[i]}.scale", prior.Scales[i]);
            }

            omega = CorrelationMatrix($"{name}.correlation", q, correlation);
        }

        // u_g = diag(scale) L z_g. Each vector below spans groups, including unused keys.
        for (var i = 0; i < q; i++)
        {
            scales[i] ??= Parameter($"{paths[i]}.scale", prior.Scales[i]);
            standard[i] = Parameter($"{paths[i]}.z", new Normal(0, 1), dimension);
            var value = GroupEffect.Transform(i, standard, scales, omega?.Cholesky);
            effects[i] = Deterministic($"{paths[i]}.effect", value, dimension);
            _outputs[^1] = _outputs[^1] with { EffectColumn = design.Schema.Columns[i] };
        }

        return new GroupEffect(block, design, block.Groups, Array.AsReadOnly(effects), scales, omega?.Cholesky);
    }

    private void CheckAvailable(string name)
    {
        if (_names.Contains(name))
        {
            throw new ArgumentException($"Duplicate declaration '{name}'.", nameof(name));
        }
    }
}
