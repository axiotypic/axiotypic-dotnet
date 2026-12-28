// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Compares a named response with prior or posterior replications, optionally by group.</summary>
    public PredictiveCheck CheckPredictions(ParameterDraws source, string name, ulong seed,
        PredictionGroups? groups = null, CancellationToken cancellationToken = default) =>
        Compile().CheckPredictions(source, name, seed, groups, cancellationToken);

    /// <inheritdoc cref="CompiledModel.CheckStatistics"/>
    public ReducedPredictions CheckStatistics(ParameterDraws source, string name, ulong seed,
        DataStatistic? statistic = null, PredictionGroups? groups = null, DataStatistic? byGroup = null,
        CancellationToken cancellationToken = default) =>
        Compile().CheckStatistics(source, name, seed, statistic, groups, byGroup, cancellationToken);

    /// <inheritdoc cref="CompiledModel.CheckSuppliedStatistics"/>
    public ReducedPredictions CheckSuppliedStatistics(ParameterDraws source, ObservationTarget target,
        ReadOnlySpan<double> observations, ReadOnlySpan<string> simulationKeys, ulong seed,
        DataStatistic? statistic = null, PredictionGroups? groups = null, DataStatistic? byGroup = null,
        CancellationToken cancellationToken = default) =>
        Compile().CheckSuppliedStatistics(source, target, observations, simulationKeys, seed, statistic, groups, byGroup,
            cancellationToken);

    internal ObservedFactor UpdateObservation(ParameterDraws source, string name, PredictionGroups? groups,
        CancellationToken cancellationToken) =>
        CompiledModel.RequireObservation(_observations, source, name, groups, cancellationToken);
}
