// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent draws from the declared priors and derived quantities, before conditioning on data.</summary>
/// <remarks>
/// A prior predictive check simulates observations from these draws. If a model
/// for the number of calls per day usually predicts millions of calls for a small
/// office, check the prior and the time units before fitting.
/// </remarks>
public sealed class PriorDraws : ParameterDraws
{
    internal PriorDraws(ulong seed, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters)
        : base(seed, variables, parameters) { }

    internal PriorDraws(SavedDraws saved) : base(saved) { }
}
