// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class ModelScope
{
    /// <inheritdoc cref="Model.Observe(string, MultivariateNormal, ReadOnlyTensorSpan{double})"/>
    public void Observe(string name, MultivariateNormal distribution, ReadOnlyTensorSpan<double> observed) =>
        _model.Observe(Qualify(name), distribution, observed);

    /// <inheritdoc cref="Model.Outcome(string, MultivariateNormal, int)"/>
    public void Outcome(string name, MultivariateNormal distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);
}
