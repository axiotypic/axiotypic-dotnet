// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Identifies the rows and prediction question of a named observation before fitting.</summary>
    /// <remarks>
    /// Call once after Observe. Earlier compiled models retain their original observations.
    /// Draws from an earlier fit cannot acquire keys by changing the model after sampling.
    /// </remarks>
    public void IdentifyObservations(ObservationTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var index = _observations.FindIndex(row => row.Name == target.Name);
        if (index < 0)
        {
            throw new ArgumentException($"No observed likelihood named '{target.Name}'.", nameof(target));
        }

        var factor = _observations[index];
        if (factor.Target is not null)
        {
            throw new InvalidOperationException($"Observation '{target.Name}' already has a target.");
        }

        // A Gaussian process has one joint term for all its rows. Other terms each represent one row.
        ObservationTarget.CheckCount(target, factor.Terms.Process is null ? factor.Terms.Length : factor.Data.Length);
        _observations[index] = factor with { Target = target };
        _densityId = new object();
    }

    /// <summary>Evaluates one named observation factor at every posterior draw, including normalizing constants.</summary>
    /// <remarks>
    /// The result keeps rows separate so you can estimate how well the model predicts one row at a time.
    /// For example, <c>model.LogLikelihood(fit, "events").Loo()</c> estimates leave-one-out accuracy for
    /// the response named events. To leave out all rows of one group together, call
    /// <see cref="PointwiseLogLikelihood.ByGroup"/> before scoring.
    /// </remarks>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default) => Compile().LogLikelihood(source, name, cancellationToken);
}
