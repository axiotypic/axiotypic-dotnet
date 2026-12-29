// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <inheritdoc cref="CompiledModel.LogPrior"/>
    public LogPriorDraws LogPrior(Posterior source, CancellationToken cancellationToken = default) =>
        Compile().LogPrior(source, cancellationToken);

    /// <inheritdoc cref="CompiledModel.Sensitivity"/>
    public SensitivityResult Sensitivity(Posterior source, IReadOnlyList<string>? priorNames = null,
        CancellationToken cancellationToken = default) => Compile().Sensitivity(source, priorNames, cancellationToken);
}
