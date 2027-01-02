// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class UpdateModel
{
    /// <summary>Identifies the rows of a batch observation before updating, for grouped checks.</summary>
    public void IdentifyObservations(ObservationTarget target) => _graph.IdentifyObservations(target);

    /// <summary>Checks an observation of this batch using the same source and random streams as its Simulate method.</summary>
    /// <remarks>
    /// Use draws that include this batch's evidence. Supply a pooled statistic or a group map and a statistic
    /// per group, or both. Only the statistics are retained. Callbacks must be pure functions of their input.
    /// The batch checks for all required simulation inputs before calling a statistic.
    /// </remarks>
    /// <exception cref="ArgumentException">The source, statistics or groups are incompatible with this batch.</exception>
    public ReducedPredictions CheckStatistics(ParameterDraws source, string name, ulong seed,
        DataStatistic? statistic = null, PredictionGroups? groups = null, DataStatistic? byGroup = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var factor = _graph.UpdateObservation(source, name, groups, cancellationToken);
        var plan = Prepare();
        var reduction = new PredictionReduction(name, factor.Data, factor.Target, false, statistic, groups, byGroup);
        new CompiledModel(plan).GenerateUpdateRows(source, _source, plan, seed, reduction, cancellationToken);
        return reduction.Result;
    }
}
