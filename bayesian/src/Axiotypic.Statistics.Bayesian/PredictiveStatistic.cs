// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One observed statistic and its replications, with the simulation's weights and draw order.</summary>
/// <remarks>
/// The tail probabilities compare the same statistic in the observed and replicated data. For example,
/// <see cref="AtLeastObserved"/> of 0.03 means that replications at least as large as the observation carry
/// 3% of the weight. With ties, the two inclusive tail probabilities can add up to more than one.
/// </remarks>
public sealed class PredictiveStatistic
{
    internal PredictiveStatistic(PredictiveCheck check, IReadOnlyList<string> groups, double observed,
        Func<int, int, double> replicate, CancellationToken token)
        : this(check, groups, observed)
    {
        var source = check.Source;
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < source.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                if (source.SkipPrediction(chain, draw, simulate: true))
                {
                    Replicated.MarkExcluded(chain, draw);
                    continue;
                }

                Store(chain, draw, replicate(chain, draw));
            }
        }
    }

    internal PredictiveStatistic(PredictiveCheck check, IReadOnlyList<string> groups, double observed)
    {
        Check = check;
        Groups = groups;
        Observed = observed;
        if (!double.IsFinite(observed))
        {
            throw new ArithmeticException($"Undefined observed statistic for {Description()}.");
        }

        var source = check.Source;
        Replicated = new VariableDraws(source.Chains, source.Draws, check.Name, 1, null, null, derived: true)
            .WithEstimation(source.Importance?.Normalized, source.Order);
    }

    internal void Store(int chain, int draw, double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArithmeticException($"Undefined statistic for {Description()} at chain {chain}, draw {draw}.");
        }

        Replicated.Store(chain, draw, [value], ParameterTransform.Identity);
    }

    private string Description() => Groups.Count == 0 ? $"'{Check.Name}'" : $"'{Check.Name}' in {string.Join(", ", Groups)}";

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
