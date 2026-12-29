// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Lets the coefficients of one regression block vary by group, with a shared scale per column.</summary>
    /// <remarks>
    /// The model samples independent standard normal values and transforms them using the group scales and
    /// any correlations. This is a non-centered parameterization. For a single varying intercept with scale s,
    /// the deviation for group j is s times a standard normal value zⱼ. Learning s from all groups lets groups
    /// with little data borrow information from the others.
    /// </remarks>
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
            scale.Validate(_owner, 1, nameof(prior));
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
