// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>One observed statistic and its replications, with the simulation's weights and draw order.</summary>
public sealed class PredictiveStatistic
{
    internal PredictiveStatistic(PredictiveCheck check, IReadOnlyList<string> groups, double observed,
        Func<int, int, double> replicate, CancellationToken token)
    {
        Check = check;
        Groups = groups;
        Observed = observed;
        if (!double.IsFinite(observed))
        {
            throw new ArithmeticException($"Undefined observed statistic for {Description()}.");
        }

        var simulations = check.Simulations;
        var values = new VariableDraws(simulations.Chains, simulations.Draws, check.Name, 1, null, null, derived: true);
        for (var chain = 0; chain < simulations.Chains; chain++)
        {
            for (var draw = 0; draw < simulations.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                if (simulations.Source.SkipPrediction(chain, draw, simulate: true))
                {
                    values.MarkExcluded(chain, draw);
                    continue;
                }

                var value = replicate(chain, draw);
                if (!double.IsFinite(value))
                {
                    throw new ArithmeticException($"Undefined statistic for {Description()} at chain {chain}, draw {draw}.");
                }

                values.Store(chain, draw, [value], ParameterTransform.Identity);
            }
        }

        Replicated = values.WithEstimation(simulations.Importance?.Normalized, simulations.Order);

        string Description() => groups.Count == 0 ? $"'{check.Name}'" : $"'{check.Name}' in {string.Join(", ", groups)}";
    }

    /// <summary>Gets the check, including the source and prediction target.</summary>
    public PredictiveCheck Check { get; }
    /// <summary>Gets the group names in argument order, or an empty list for a pooled statistic.</summary>
    public IReadOnlyList<string> Groups { get; }
    /// <summary>Gets the statistic evaluated on the observed values.</summary>
    public double Observed { get; }
    /// <summary>Gets one value per joint draw. Zero-weight draws have no value and are excluded from estimates.</summary>
    public VariableDraws Replicated { get; }
    /// <summary>Gets the upper-tail probability including ties.</summary>
    public double AtLeastObserved => Replicated.Probability(value => value >= Observed);
    /// <summary>Gets the lower-tail probability including ties.</summary>
    public double AtMostObserved => Replicated.Probability(value => value <= Observed);
    /// <summary>Gets the upper-tail probability excluding ties.</summary>
    public double AboveObserved => Replicated.Probability(value => value > Observed);
    /// <summary>Gets the lower-tail probability excluding ties.</summary>
    public double BelowObserved => Replicated.Probability(value => value < Observed);
}
