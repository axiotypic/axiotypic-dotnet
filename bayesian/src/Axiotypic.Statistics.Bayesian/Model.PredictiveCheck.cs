// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Compares a named response with prior or posterior replications, optionally by group.</summary>
    /// <remarks>
    /// For a posterior check, simulate a new dataset at each parameter draw and compare
    /// a feature of those replications with the same feature of the observed data. The
    /// observations also helped fit the model. To assess accuracy on new data, use
    /// held-out observations or cross-validation.
    /// </remarks>
    /// <example>
    /// Check whether a Poisson model produces as many days without events as the data show.
    /// A small upper-tail probability suggests the model rarely reproduces that many zeros.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var model = new Model();
    /// var rate = model.Parameter("rate", new Gamma(2, 1));
    /// model.Observe("events", new Poisson(rate), Response.Poisson([0, 3, 0, 5, 2, 0]));
    /// var fit = model.Sample(new NutsOptions(42));
    /// var check = model.CheckPredictions(fit, "events", 43);
    /// var zeros = check.Statistic(values =&gt; System.MemoryExtensions.Count(values, 0.0));
    /// System.Console.WriteLine(zeros.AtLeastObserved);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let rate = model.Parameter("rate", Gamma(2., 1.))
    /// let events = Response.Poisson(ReadOnlySpan [| 0; 3; 0; 5; 2; 0 |])
    /// model.Observe("events", Poisson rate, events)
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let check = model.CheckPredictions(fit, "events", 43UL)
    /// let zeros = check.Statistic(fun values -&gt; MemoryExtensions.Count(values, 0.))
    /// printfn "%g" zeros.AtLeastObserved
    /// </code>
    /// </example>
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
