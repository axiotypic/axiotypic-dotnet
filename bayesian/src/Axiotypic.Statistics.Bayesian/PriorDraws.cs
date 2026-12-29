// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent draws from the declared priors and derived quantities, before conditioning on data.</summary>
public sealed class PriorDraws : ParameterDraws
{
    internal PriorDraws(ulong seed, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters)
        : base(seed, variables, parameters) { }

    internal PriorDraws(SavedDraws saved) : base(saved) { }
}
