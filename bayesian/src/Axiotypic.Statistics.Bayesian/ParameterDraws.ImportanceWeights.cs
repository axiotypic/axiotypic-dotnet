// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

public closed partial class ParameterDraws
{
    /// <summary>Gets the number of evidence updates since the original draws.</summary>
    public uint UpdateCount => this switch
    {
        UpdatedPosterior updated => updated.UpdateDiagnostics.Update,
        ResampledPosterior resampled => resampled.UpdateDiagnostics.Update,
        _ => Import?.UpdateCount ?? 0,
    };

    internal Posterior? GetOriginalFit() => this switch
    {
        UpdatedPosterior updated => updated.OriginalFit,
        ResampledPosterior resampled => resampled.OriginalFit,
        _ => this as Posterior,
    };

    /// <summary>Begins a graph for new observations and optional new conditional parameters.</summary>
    public UpdateModel BeginUpdate() => new(this);

    /// <summary>Applies an incremental log likelihood or log importance ratio to each joint draw.</summary>
    /// <remarks>Supply only the increment. Negative infinity excludes a draw. NaN and positive infinity are invalid.</remarks>
    public UpdatedPosterior Reweight(Func<JointDraw, double> logRatio, bool smooth = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(logRatio);
        cancellationToken.ThrowIfCancellationRequested();
        var raw = new double[checked(Chains * Draws)];
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                raw[c * Draws + d] = IsExcluded(c, d) ? double.NegativeInfinity
                    : Accumulate(c, d, logRatio(new JointDraw(this, c, d)));
            }
        }

        return new UpdatedPosterior(this, Variables.ToArray(), Parameters, raw, Seed, smooth, cancellationToken);
    }

    /// <summary>Applies a [chain, draw] tensor of incremental log ratios, including strided views.</summary>
    public UpdatedPosterior ReweightLogRatios(ReadOnlyTensorSpan<double> logRatios, bool smooth = true,
        CancellationToken cancellationToken = default)
    {
        if (!logRatios.Lengths.SequenceEqual([Chains, Draws]))
        {
            throw new ArgumentException("Supply one log ratio per [chain, draw].", nameof(logRatios));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var raw = new double[checked(Chains * Draws)];
        for (var c = 0; c < Chains; c++)
        {
            for (var d = 0; d < Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                raw[c * Draws + d] = IsExcluded(c, d) ? double.NegativeInfinity : Accumulate(c, d, logRatios[c, d]);
            }
        }

        return new UpdatedPosterior(this, Variables.ToArray(), Parameters, raw, Seed, smooth, cancellationToken);
    }

    // A finite log weight can recover even if its normalized weight rounded to zero.
    internal bool IsExcluded(int chain, int draw) => Importance?.Raw[chain * Draws + draw] == double.NegativeInfinity;

    // Recoverable rows still have conditional means, but cannot contribute to a simulation.
    internal bool SkipPrediction(int chain, int draw, bool simulate) =>
        IsExcluded(chain, draw) || simulate && Importance?.Normalized[chain * Draws + draw] == 0;

    internal double Accumulate(int chain, int draw, double increment)
    {
        var previous = Importance?.Raw[chain * Draws + draw] ?? 0;
        var sum = previous + increment;
        if (double.IsNaN(sum) || double.IsPositiveInfinity(sum) ||
            double.IsNegativeInfinity(sum) && double.IsFinite(previous) && double.IsFinite(increment))
        {
            throw new ArithmeticException($"Invalid log weight at chain {chain}, draw {draw}.");
        }

        return sum;
    }
}
