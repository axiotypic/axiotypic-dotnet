// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class CompiledModel
{
    /// <summary>Simulates once in declaration order after validating the observed response and any keyed labels.</summary>
    /// <remarks>
    /// Use the same seed as Simulate for the same replications. Grouped checks need a declared observation target
    /// and one scalar per row. A group label only slices rows. It does not change any fitted effects.
    /// </remarks>
    public PredictiveCheck CheckPredictions(ParameterDraws source, string name, ulong seed,
        PredictionGroups? groups = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        var factor = Array.Find(_observations, row => row.Name == name)
            ?? throw new InvalidOperationException($"No observed data for '{name}'. A prediction-only outcome has no observations.");
        if (factor.UpperCounts is not null)
        {
            throw new InvalidOperationException($"'{name}' has count ranges. Apply the same reporting rule to simulated counts first.");
        }

        if (groups is not null)
        {
            groups.Validate(factor.Target, name);
            if (factor.Data.Length != groups.RowKeys.Count)
            {
                throw new InvalidOperationException($"Grouped checks for '{name}' require one scalar response per row.");
            }
        }

        var simulations = Simulate(source, seed, cancellationToken);
        return new PredictiveCheck(name, factor.Data, factor.Target, simulations, groups, supplied: false);
    }
}
