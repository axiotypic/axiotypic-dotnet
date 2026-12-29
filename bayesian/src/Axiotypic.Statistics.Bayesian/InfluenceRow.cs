// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The effect of deleting one keyed observation on a scalar posterior mean.</summary>
public sealed class InfluenceRow
{
    internal InfluenceRow(string rowKey, RefitAttempt attempt, double fullMean)
    {
        RowKey = rowKey;
        Attempt = attempt;
        Change = attempt.Estimate?.Mean - fullMean;
    }

    /// <summary>Gets the key of the row omitted from training.</summary>
    public string RowKey { get; }
    /// <summary>Gets the original score diagnostics, stream, outcome, sampling check and any failure.</summary>
    public RefitAttempt Attempt { get; }
    /// <summary>Gets the training estimate and its Monte Carlo uncertainty, or null without a checked estimate.</summary>
    public ElementSummary? Omitted => Attempt.Estimate;
    /// <summary>Gets the omitted mean minus the full mean, or null without a checked estimate.</summary>
    public double? Change { get; }
}
