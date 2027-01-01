// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <inheritdoc cref="CompiledModel.CheckSurvival"/>
    /// <example>
    /// Compare the chance of going past week 6 with the same chance in each simulated dataset.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var scale = model.Parameter("scale", new LogNormal(2, 1));
    /// ValueRange[] weeks = [ValueRange.Exactly(3), ValueRange.Exactly(5), ValueRange.Above(6), ValueRange.Exactly(8)];
    /// model.Observe("relapse", new Weibull(1.5, scale), weeks);
    /// var fit = model.Sample(new NutsOptions(42));
    /// var check = model.CheckSurvival(fit, "relapse", 43);
    /// var observed = check.Observed.SurvivalProbability(6);
    /// var simulated = check.GetSimulated(chain: 0, draw: 0).SurvivalProbability(6);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let scale = model.Parameter("scale", LogNormal(2., 1.))
    /// let weeks = [| ValueRange.Exactly 3.; ValueRange.Exactly 5.; ValueRange.Above 6.; ValueRange.Exactly 8. |]
    /// model.Observe("relapse", Weibull(1.5, scale), weeks)
    /// let fit = model.Sample(NutsOptions 42UL)
    /// let check = model.CheckSurvival(fit, "relapse", 43UL)
    /// let observed = check.Observed.SurvivalProbability 6.
    /// let simulated = check.GetSimulated(0, 0).SurvivalProbability 6.
    /// </code>
    /// </example>
    public SurvivalCheck CheckSurvival(ParameterDraws source, string name, ulong seed,
        CancellationToken cancellationToken = default) =>
        Compile().CheckSurvival(source, name, seed, cancellationToken);
}
