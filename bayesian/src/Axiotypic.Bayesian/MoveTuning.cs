// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>The scale of one element of a new parameter during the moves.</summary>
/// <param name="Parameter">The name of the new parameter.</param>
/// <param name="Element">The position in the parameter, counted from zero.</param>
/// <param name="Value">
/// The standard deviation for one fitted row, on the unconstrained scale: the logarithm of a positive value, or the log odds of a
/// value between 0 and 1. The step size is a multiple of it.
/// </param>
public sealed record MoveScale(string Parameter, int Element, double Value);

/// <summary>How <see cref="UpdateModel.ResampleAndMove"/> chose its step size and scales.</summary>
/// <remarks>Tuning uses separate runs that end before the first recorded move. None of their draws are in the result.</remarks>
/// <param name="Succeeded">
/// Whether tuning found a step size that moves every new parameter. It is false if the recorded sweeps left more than a
/// quarter of the draws of any chain where they started.
/// </param>
/// <param name="Transitions">The number of discarded transitions, over all the runs.</param>
/// <param name="Divergences">How many of them ended in a divergence.</param>
/// <param name="MeanAcceptance">The average acceptance over them. The target is 0.8.</param>
/// <param name="DistinctStarts">How many different weighted draws the runs started from.</param>
/// <param name="Scales">The scale of every element of every new parameter, in the order of declaration.</param>
public sealed record MoveTuning(bool Succeeded, int Transitions, int Divergences, double MeanAcceptance,
    int DistinctStarts, IReadOnlyList<MoveScale> Scales)
{
    internal const int Runs = 8;

    // The share of the draws of a chain that can stay in place. One sweep that works keeps up to a fifth of them, and
    // draws near the narrow end of a funnel can stay for several. In trials with starts in a steep tail, one chain with
    // more than this made the mean of all the draws wrong by up to 1.7 standard deviations.
    internal const double UnmovedLimit = 0.25;

    // The sum rounds up to the next run if the offset is just below one, so the last run needs a limit.
    internal static int StartIndex(int run, double offset, int draws) =>
        Math.Min((int)((run + offset) * draws / Runs), draws - 1);

    /// <summary>Gets a sentence that says what went wrong, or null.</summary>
    public string? Warning => !Succeeded
        ? "Tuning found no step size that moves every new parameter. Treat the draws as resampled copies. " +
          "Refit the model with the new parameters and all the data."
        : DistinctStarts == 1
            ? "Every tuning run started from the same draw, so the scales describe the new parameters for one fitted row only."
            : null;

    /// <summary>Compares the scales by value.</summary>
    public bool Equals(MoveTuning? other) => other is not null && Succeeded == other.Succeeded &&
        Transitions == other.Transitions && Divergences == other.Divergences &&
        MeanAcceptance.Equals(other.MeanAcceptance) && DistinctStarts == other.DistinctStarts &&
        Scales.SequenceEqual(other.Scales);

    /// <inheritdoc />
    public override int GetHashCode() =>
        HashCode.Combine(Succeeded, Transitions, Divergences, MeanAcceptance, DistinctStarts, Scales.Count);
}
