// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checked predictions for disjoint folds, with one contribution per scoring unit.</summary>
public sealed class CrossValidationReport
{
    internal CrossValidationReport(ValidationFold[] attempts, ValidationUnit[] units)
    {
        Attempts = Array.AsReadOnly(attempts);
        Pointwise = Array.AsReadOnly(units);
        Completed = attempts.Count(a => a.Status != RefitStatus.NotStarted);
        if (attempts.All(a => a.Status == RefitStatus.Succeeded))
        {
            Elpd = PredictiveScore.Total(Array.ConvertAll(units, unit => unit.Elpd!.Value));
        }
    }

    /// <summary>Gets every scheduled fit in order of first occurrence of the fold keys.</summary>
    public IReadOnlyList<ValidationFold> Attempts { get; }
    /// <summary>Gets the joint contributions in order of first occurrence of the unit keys.</summary>
    public IReadOnlyList<ValidationUnit> Pointwise { get; }
    /// <summary>Gets the number of finished attempts, including failures and interruptions.</summary>
    public int Completed { get; }
    /// <summary>Gets whether every fold passed its checks and scored all its units.</summary>
    public bool IsComplete => Elpd.HasValue;
    /// <summary>Gets the total log predictive density, or null if any fold is incomplete.</summary>
    public double? Elpd { get; }
}
