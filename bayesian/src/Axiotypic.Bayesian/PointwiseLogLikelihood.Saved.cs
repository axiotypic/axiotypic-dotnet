// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class Posterior
{
    private readonly PointwiseLogLikelihood[] _logLikelihoods = [];

    internal IReadOnlyList<PointwiseLogLikelihood> LogLikelihoods => _logLikelihoods;

    /// <summary>Adds log likelihoods to these draws, so that <see cref="ParameterDraws.Save"/> includes them.</summary>
    /// <param name="logLikelihoods">Log likelihoods of draws from the same run, each with a different name.</param>
    /// <returns>The same draws with the log likelihoods. <see cref="Keep"/> and updates leave them out again.</returns>
    /// <remarks>
    /// A file with log likelihoods has values computed from each training row, so <see cref="ParameterDraws.TrainingData"/>
    /// becomes <see cref="Axiotypic.Numerics.Serialization.SavedTrainingData.Derived"/>. The file does not hold the
    /// responses, but a reader can often work them out from the log likelihoods and the parameters.
    /// </remarks>
    public Posterior WithLogLikelihoods(params PointwiseLogLikelihood[] logLikelihoods)
    {
        ArgumentNullException.ThrowIfNull(logLikelihoods);
        var names = _logLikelihoods.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var item in logLikelihoods)
        {
            ArgumentNullException.ThrowIfNull(item, nameof(logLikelihoods));

            // Every selection of variables from one run shares its diagnostics.
            if (!ReferenceEquals(item.Source.Sampler, Sampler))
            {
                throw new ArgumentException($"The log likelihood '{item.Name}' belongs to other draws.", nameof(logLikelihoods));
            }

            if (!names.Add(item.Name))
            {
                throw new ArgumentException($"Duplicate log likelihood '{item.Name}'.", nameof(logLikelihoods));
            }
        }

        return new(this, [.. _logLikelihoods, .. logLikelihoods]);
    }

    /// <summary>Gets a log likelihood that <see cref="WithLogLikelihoods"/> added, also after a reload.</summary>
    /// <exception cref="InvalidOperationException">These draws have no log likelihood with this name.</exception>
    public PointwiseLogLikelihood LogLikelihood(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Array.Find(_logLikelihoods, item => item.Name == name) ?? throw new InvalidOperationException(
            (IsReloaded ? "TrainingDataRequired. " : "") + $"These draws have no log likelihood named '{name}'. " +
            "Evaluate it with the fitted model, and add it with WithLogLikelihoods before you save the draws.");
    }
}

public sealed partial class PointwiseLogLikelihood
{
    /// <summary>Restores values from a file, which does not hold the responses.</summary>
    internal PointwiseLogLikelihood(Posterior source, string name, string distribution, LikelihoodKind kind, double[] values,
        int length, int[]? keys)
    {
        Source = source;
        Distribution = distribution;
        _values = values;
        _target = new ScoringTarget(name, kind, null, null, null);
        IsGrouped = keys is not null;
        Units = Array.AsReadOnly(keys ?? Enumerable.Range(0, length).ToArray());
    }

    private PointwiseLogLikelihood(Posterior source, PointwiseLogLikelihood other)
    {
        Source = source;
        Distribution = other.Distribution;
        _values = other._values;
        _target = other._target;
        IsGrouped = other.IsGrouped;
        Units = other.Units;
    }

    /// <summary>Gets whether a unit is a group of rows, so that the rows cannot be grouped again.</summary>
    internal bool IsGrouped { get; }

    internal double[] Values => _values;

    internal PointwiseLogLikelihood For(Posterior source) => new(source, this);
}
