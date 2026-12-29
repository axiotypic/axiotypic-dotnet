// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checked changes to a named posterior mean after leaving out selected rows.</summary>
public sealed class InfluenceReport
{
    internal InfluenceReport(InfluenceTarget target, PredictiveScore original, ElementSummary full, RefitAttempt[] attempts)
    {
        Target = target;
        Original = original;
        Full = full;
        Rows = Array.AsReadOnly(Array.ConvertAll(attempts, attempt =>
            new InfluenceRow(target.Observations.RowKeys[attempt.Original.Unit], attempt, full.Mean)));
    }

    /// <summary>Gets the quantity, scale and population requirements.</summary>
    public InfluenceTarget Target { get; }
    /// <summary>Gets the original score and all its warnings, without replacements.</summary>
    public PredictiveScore Original { get; }
    /// <summary>Gets the full-data estimate and its Monte Carlo uncertainty.</summary>
    public ElementSummary Full { get; }
    /// <summary>Gets one result per selected key in request order, including attempts that never started.</summary>
    public IReadOnlyList<InfluenceRow> Rows { get; }
    /// <summary>Gets whether every requested deletion yielded a checked change.</summary>
    public bool IsComplete => Rows.All(row => row.Change.HasValue);
}
