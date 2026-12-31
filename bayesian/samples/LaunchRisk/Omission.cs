// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>How far one flight moves the posterior and the predictions.</summary>
/// <remarks>
/// <para>
/// Each number is a Kullback-Leibler divergence: the average of ln(p / q) if p is right. It is zero if p and q agree, and
/// it depends on which of the two comes first. "All" is the posterior of every flight, and "rest" is the posterior
/// without one of them.
/// </para>
/// <para>
/// Let f be the chance of what happened on that flight. Bayes' rule makes the ratio of the two posterior densities equal
/// to f / F, where F is the average of f over the rest. So both divergences between the posteriors need only averages of
/// ln(f) and F.
/// </para>
/// </remarks>
/// <param name="AllToRest">The average of ln(all / rest) over the posterior of every flight.</param>
/// <param name="RestToAll">The average of ln(rest / all) over the posterior of the rest.</param>
/// <param name="PredictedAllToRest">
/// The same comparison for the predicted results, added over the temperatures of the original flights.
/// </param>
/// <param name="PredictedRestToAll">That sum with the two sets of predictions the other way round.</param>
public sealed record Omission(double AllToRest, double RestToAll, double PredictedAllToRest, double PredictedRestToAll)
{
    /// <summary>Gets a standard error for each number, or null for an integral. The error comes from the limited draws.</summary>
    public Omission? StandardErrors { get; private init; }

    /// <summary>Gets the standard error of the change in a mean, or null if the refit failed and there is no change.</summary>
    public static double? ErrorOfChange(InfluenceReport report, InfluenceRow row)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(row);
        return row.Omitted is { } omitted
            ? double.Hypot(report.Full.MonteCarloStandardError, omitted.MonteCarloStandardError) : null;
    }

    /// <summary>Compares the integrals from <see cref="FlightIntegral.All"/> and <see cref="FlightIntegral.Without"/>.</summary>
    public static Omission FromIntegrals(FlightPosterior all, FlightPosterior rest, int omitted)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(rest);
        return Create(all.LogEvidence - rest.LogEvidence, all.LogChances[omitted], rest.LogChances[omitted], all.Chances,
            rest.Chances);
    }

    /// <summary>Compares the fit of every flight with a fit of the rest.</summary>
    /// <param name="all">A fit of <see cref="LaunchModel.Build"/>.</param>
    /// <param name="refit">The model from <see cref="LaunchModel.Rebuild"/>.</param>
    /// <param name="rest">A fit of that model.</param>
    /// <param name="trouble">What happened on the flight that was left out.</param>
    public static Omission FromFits(Posterior all, RefitModel refit, Posterior rest, int trouble)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(refit);
        ArgumentNullException.ThrowIfNull(rest);
        var omitted = refit.Split.HeldOutRows[0];
        var before = all["logChance"].Summary(omitted);
        var after = rest["omittedLogChance"].Summary();
        var next = rest["chance"].Summary(omitted);
        var (first, second) = (all["chance"].Summaries(), rest["chance"].Summaries());

        // The error of a logarithm is the relative error. The two averages over the rest share their draws, so add their
        // errors. That is the largest that the error of the difference can be.
        var predicted = next.MonteCarloStandardError / (trouble == 1 ? next.Mean : 1 - next.Mean);
        return Create(refit.LogPredictiveDensity(rest), before.Mean, after.Mean, MeanChances(all), MeanChances(rest)) with
        {
            StandardErrors = new Omission(double.Hypot(before.MonteCarloStandardError, predicted),
                after.MonteCarloStandardError + predicted, PredictedError(first, second), PredictedError(second, first)),
        };
    }

    /// <summary>Gets the mean chance of trouble at the temperature of every original flight.</summary>
    public static double[] MeanChances(Posterior fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return [.. fit["chance"].Summaries().Select(row => row.Mean)];
    }

    /// <summary>Adds the divergence between two predicted chances over several yes or no results.</summary>
    public static double Predicted(IReadOnlyList<double> first, IReadOnlyList<double> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return first.Zip(second, (p, q) => (p * Math.Log(p / q)) + ((1 - p) * Math.Log((1 - p) / (1 - q)))).Sum();
    }

    // The chances at different temperatures come from the same draws, so their errors go together. Add the sizes of the
    // effects for each fit, and then combine the two fits. The last part is for a divergence so near zero that its slope
    // is zero as well. Errors alone then give a positive divergence.
    private static double PredictedError(IReadOnlyList<ElementSummary> first, IReadOnlyList<ElementSummary> second)
    {
        var (byFirst, bySecond, curvature) = (0.0, 0.0, 0.0);
        foreach (var (p, q) in first.Zip(second))
        {
            var (chance, other, variance) = (p.Mean, q.Mean, q.Mean * (1 - q.Mean));
            byFirst += Math.Abs(Math.Log(chance * (1 - other) / (other * (1 - chance)))) * p.MonteCarloStandardError;
            bySecond += Math.Abs(other - chance) / variance * q.MonteCarloStandardError;
            curvature += (Math.Pow(p.MonteCarloStandardError, 2) + Math.Pow(q.MonteCarloStandardError, 2)) / (2 * variance);
        }

        return double.Hypot(byFirst, bySecond) + curvature;
    }

    private static Omission Create(double logPredicted, double averageOverAll, double averageOverRest,
        IReadOnlyList<double> all, IReadOnlyList<double> rest) =>
        new(averageOverAll - logPredicted, logPredicted - averageOverRest, Predicted(all, rest), Predicted(rest, all));
}
