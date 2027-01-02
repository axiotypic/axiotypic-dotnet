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
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior) =>
        DeclareGroupEffects(name, block, prior, null);

    /// <summary>Lets the coefficients of one regression block vary by group, and chooses what the sampler moves.</summary>
    /// <param name="name">The name of the block. It starts the names of the scales and effects.</param>
    /// <param name="block">The varying block of the regression.</param>
    /// <param name="prior">The prior for each scale, and for the correlations if the block has them.</param>
    /// <param name="coefficients">
    /// The population coefficients of the same regression. A varying column uses the coefficient of the population column
    /// with the same name. If there is none, its population value is zero.
    /// </param>
    /// <param name="coordinates">The values that the sampler moves. One choice covers every column of the block.</param>
    /// <returns>The deviations of the groups from the population coefficients, in either form.</returns>
    /// <remarks>
    /// Both forms describe the same model. Take a varying intercept with population value β and scale s.
    /// <see cref="GroupCoordinates.StandardNormal"/> samples zⱼ from a standard normal distribution for group j, and the
    /// deviation is s zⱼ. <see cref="GroupCoordinates.GroupMeans"/> samples the intercept θⱼ of the group from a normal
    /// distribution with mean β and standard deviation s, and the deviation is θⱼ − β.
    /// <para>
    /// With many rows per group, the data fix each θⱼ closely, but not how it splits into β and a deviation. The sampler
    /// then moves faster along θⱼ. With few rows per group, the scale s decides how far the θⱼ can spread, and the
    /// standard normal values are easier to sample.
    /// </para>
    /// <para>
    /// A summary then has a value such as <c>school.intercept.mean</c> for each group instead of
    /// <c>school.intercept.z</c>. The names of the scales and effects stay the same.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the prior does not match the block, a value of the design is missing, or the
    /// coefficients belong to another model.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The coordinates are not one of the defined values.</exception>
    public GroupEffect GroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior, CoefficientExpr coefficients,
        GroupCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Values.Owner != _owner)
        {
            throw new ArgumentException("Use coefficients from this model.", nameof(coefficients));
        }

        if (!Enum.IsDefined(coordinates))
        {
            throw new ArgumentOutOfRangeException(nameof(coordinates), coordinates, "Choose one of the defined coordinates.");
        }

        return DeclareGroupEffects(name, block, prior, coordinates == GroupCoordinates.GroupMeans ? coefficients : null);
    }

    // The group means need the population coefficients. Without them, the sampler moves standard normal values.
    private GroupEffect DeclareGroupEffects(string name, VaryingBlock block, GaussianGroupPrior prior,
        CoefficientExpr? population)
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
            CheckAvailable($"{paths[i]}.{(population is null ? "z" : "mean")}");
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

        // The group means have a location and a scale of their own, so each declares a choice. One choice covers them all.
        var choices = _choices.Count;
        // u_g = diag(scale) L z_g. Each vector below spans groups, including unused keys. For the group means, column i of
        // that equation gives θ_i a normal prior, conditional on the columns before it.
        for (var i = 0; i < q; i++)
        {
            scales[i] ??= Parameter($"{paths[i]}.scale", prior.Scales[i]);
            Expr value;
            if (population is null)
            {
                standard[i] = Parameter($"{paths[i]}.z", new Normal(0, 1), dimension);
                value = GroupEffect.Transform(i, standard, scales, omega?.Cholesky);
            }
            else
            {
                var center = PopulationValue(population, design.Schema.Columns[i]);
                value = DeclareGroupMeans($"{paths[i]}.mean", center, i, standard, scales, omega?.Cholesky, dimension);
            }

            effects[i] = Deterministic($"{paths[i]}.effect", value, dimension);
            _outputs[^1] = _outputs[^1] with { EffectColumn = design.Schema.Columns[i] };
        }

        var result = new GroupEffect(block, design, block.Groups, Array.AsReadOnly(effects), standard, scales, omega?.Cholesky);
        CoordinatePart[] means = [.. _choices.Skip(choices).SelectMany(choice => choice.Parts)];
        _choices.RemoveRange(choices, _choices.Count - choices);
        _choices.Add(new CoordinateChoice(name, CoordinateKind.Group, IsStandardized: population is null)
        {
            Parts = means,
            Effects = population is null ? result : null,
            OwnName = $"{paths[0]}.effect",
        });
        return result;
    }

    // Standard normal values do not say which coefficients the group means lie around. The regression that uses both does. If it
    // has no coefficient for a column, the means of that column lie around zero, as in DeclareGroupMeans.
    private void FindPopulation(GroupEffect[] effects, CoefficientExpr population)
    {
        foreach (var effect in effects)
        {
            var index = _choices.FindIndex(choice => choice.Effects == effect);
            if (index >= 0)
            {
                _choices[index] = _choices[index] with { Parts = LinkGroupMeans(effect, population), Effects = null };
            }
        }
    }

    private static CoordinatePart[] LinkGroupMeans(GroupEffect effect, CoefficientExpr population)
    {
        Expr?[] centers = [.. effect.Design.Schema.Columns.Select(column => PopulationValue(population, column))];
        // Column i of θ_g = β + diag(scale) L z_g, as in DeclareGroupMeans.
        var standard = effect.Standard;
        var parts = new CoordinatePart[centers.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var location = centers[i];
            for (var j = 0; j < i; j++)
            {
                if (effect.Factor(i, j) is { } factor)
                {
                    var shift = factor * standard[j];
                    location = location is null ? shift : location + shift;
                }
            }

            parts[i] = new(standard[i], location ?? Expr.Constant(0), effect.Factor(i, i)!);
        }

        return parts;
    }

    private Expr DeclareGroupMeans(string name, Expr? center, int i, Expr[] standard, Expr[] scales, CholeskyExpr? factor,
        Dimension dimension)
    {
        var mean = center;
        var deviation = scales[i];
        if (factor is not null)
        {
            deviation *= factor[i, i];
            for (var j = 0; j < i; j++)
            {
                var shift = scales[i] * factor[i, j] * standard[j];
                mean = mean is null ? shift : mean + shift;
            }
        }

        mean ??= Expr.Constant(0);
        var values = Parameter(name, new Normal(mean, deviation), dimension);
        // The density uses this only for the columns after it, but a predictor for new groups checks every column.
        standard[i] = (values - mean) / deviation;
        return center is null ? values : values - center;
    }

    private static Expr? PopulationValue(CoefficientExpr population, DesignColumn column)
    {
        foreach (var candidate in population.Schema.Columns)
        {
            // An intercept has no components, so a predictor that is named "Intercept" cannot take its place.
            if (candidate.Components.Count == column.Components.Count
                && string.Equals(candidate.DisplayName, column.DisplayName, StringComparison.Ordinal))
            {
                return population.Values[candidate.Index];
            }
        }

        return null;
    }

    private void CheckAvailable(string name)
    {
        if (_names.Contains(name))
        {
            throw new ArgumentException($"Duplicate declaration '{name}'.", nameof(name));
        }
    }
}
