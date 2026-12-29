// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A named scalar whose posterior mean has the same meaning and scale in the full and training fits.</summary>
/// <remarks>
/// The name, scale and population are caller declarations. Use the same parameter or deterministic calculation
/// in every fit. The library can check the name, shape and role, but cannot infer the units of an expression.
/// </remarks>
public sealed class InfluenceTarget
{
    /// <summary>Declares the keyed response and the scalar to estimate after deleting individual rows.</summary>
    /// <param name="observations">The prediction question and ordered keys of the original data.</param>
    /// <param name="name">A scalar parameter or deterministic output in every fit.</param>
    /// <param name="scale">The meaning and units of the reported scalar.</param>
    /// <param name="requiredPopulations">
    /// Optional labels in observation order. Supply them only if every label must remain represented in training.
    /// They do not define which rows to delete or score.
    /// </param>
    public InfluenceTarget(ObservationTarget observations, string name, string scale, PredictionGroups? requiredPopulations = null)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(scale);
        requiredPopulations?.Validate(observations, observations.Name, nameof(requiredPopulations));
        Observations = observations;
        Name = name;
        Scale = scale;
        RequiredPopulations = requiredPopulations;
    }

    /// <summary>Gets the response and ordered observation keys.</summary>
    public ObservationTarget Observations { get; }
    /// <summary>Gets the name of the scalar.</summary>
    public string Name { get; }
    /// <summary>Gets the declared reporting scale.</summary>
    public string Scale { get; }
    /// <summary>Gets the labels required in training, or null when no label constraint was declared.</summary>
    public PredictionGroups? RequiredPopulations { get; }

    internal void CheckPopulation(RefitSplit split)
    {
        if (RequiredPopulations is { } groups)
        {
            var label = groups.Labels[split.HeldOutRows[0]];
            if (!split.TrainingRows.Any(i => groups.Labels[i] == label))
            {
                throw new InvalidOperationException($"Deleting the last row of population '{label}' makes '{Name}' undefined.");
            }
        }
    }

    internal VariableDraws Scalar(Posterior fit)
    {
        var variable = fit.FindVariable(Name);
        if (variable is null)
        {
            throw new ArgumentException($"The fit has no quantity named '{Name}'. Declare it in both models.", nameof(fit));
        }

        if (variable.Length != 1 || variable.Dimension is not null)
        {
            throw new ArgumentException($"'{Name}' must be a scalar. Declare a scalar calculation for a vector.", nameof(fit));
        }

        return variable;
    }
}
