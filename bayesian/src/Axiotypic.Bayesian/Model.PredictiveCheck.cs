// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Compares a named response with prior or posterior replications, optionally by group.</summary>
    public PredictiveCheck CheckPredictions(ParameterDraws source, string name, ulong seed,
        PredictionGroups? groups = null, CancellationToken cancellationToken = default) =>
        Compile().CheckPredictions(source, name, seed, groups, cancellationToken);
}
