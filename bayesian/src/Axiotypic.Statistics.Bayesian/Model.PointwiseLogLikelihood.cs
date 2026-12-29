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
    /// Each independent row gives one term, even if the row has several measurements.
    /// A Gaussian process whose curve was integrated out gives a single joint term for
    /// the entire block. For separate rows, call <see cref="PointwiseLogLikelihood.ByGroup"/>
    /// before scoring to leave out all rows of one group together.
    /// <para>
    /// To score after loading a file, compute the terms before saving and attach them
    /// with <see cref="Posterior.WithLogLikelihoods"/>. Retrieve them from the loaded
    /// draws with <see cref="Posterior.LogLikelihood"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The draws were loaded from a file.</exception>
    /// <exception cref="ArgumentException">The response is unknown or the draws do not match this model.</exception>
    /// <exception cref="ArithmeticException">A log likelihood term is not finite.</exception>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default) => Compile().LogLikelihood(source, name, cancellationToken);
}
