// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A training model and the omitted unit's joint log likelihood, built from the same parameters.</summary>
public sealed class RefitModel
{
    private readonly ObservedFactor _heldOut;

    internal RefitModel(RefitSplit split, ValidationModel model) =>
        (Split, Training, _heldOut, KeepsInputs) = (split, model.Training, model.HeldOut!, model.KeepsInputs);

    internal bool KeepsInputs { get; }

    /// <summary>Gets the partition used to build this model.</summary>
    public RefitSplit Split { get; }

    /// <summary>Gets the model to fit without the held-out responses.</summary>
    public CompiledModel Training { get; }

    /// <summary>Returns the log of the mean joint likelihood under draws from this training fit.</summary>
    /// <remarks>Check sampling first. RefitFlagged does this before computing any replacement.</remarks>
    /// <exception cref="ArgumentException">The posterior does not belong to this training density.</exception>
    /// <exception cref="ArithmeticException">A contribution or score is non-finite.</exception>
    public double LogPredictiveDensity(Posterior source, CancellationToken cancellationToken = default) =>
        Training.ScoreOmitted(source, _heldOut, cancellationToken);
}
