// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class PointwiseLogLikelihood
{
    /// <summary>Restores values from a file, which does not hold the responses.</summary>
    internal PointwiseLogLikelihood(Posterior source, string name, string distribution, LikelihoodKind kind, double[] values,
        int length, int[]? keys, bool[]? withoutTrials = null)
    {
        Source = source;
        Distribution = distribution;
        _values = values;
        _target = new ScoringTarget(name, kind, null, null, null) { SavedWithoutTrials = withoutTrials };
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

    /// <summary>Marks each unit whose rows have no trials at all, or gives null if there are none.</summary>
    internal bool[]? FindUnitsWithoutTrials() => _target.FindUnitsWithoutTrials(Units.Count);

    internal PointwiseLogLikelihood For(Posterior source) => new(source, this);
}
