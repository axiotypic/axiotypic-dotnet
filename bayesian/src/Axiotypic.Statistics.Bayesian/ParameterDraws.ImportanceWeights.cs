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

    /// <summary>Starts a batch of new evidence to apply to the existing draws.</summary>
    /// <remarks>
    /// Only include data the model has yet to see. Use <see cref="UpdateModel.Retain"/> to carry a variable
    /// into the result. Check <see cref="UpdateDiagnostics.RefitRecommended"/> before using the weighted estimates.
    /// </remarks>
    /// <example>
    /// Start with a uniform prior and observe three successes in four trials. The likelihood 4 p³ (1 − p)
    /// gives the most weight to draws near p = 0.75. The exact posterior is Beta(4, 2) with mean 2/3.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var model = new Model();
    /// model.Parameter("p", new Beta(1, 1));
    /// var prior = model.SamplePrior(5000, 42);
    /// var batch = prior.BeginUpdate();
    /// batch.Observe("hits", new Binomial(batch.Retain("p")), Response.Binomial([3], 4));
    /// var updated = batch.Update();
    /// if (!updated.UpdateDiagnostics.RefitRecommended)
    ///     System.Console.WriteLine(updated["p"].Summary().Mean);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// model.Parameter("p", Beta(1., 1.)) |&gt; ignore
    /// let prior = model.SamplePrior(5000, 42UL)
    /// let batch = prior.BeginUpdate()
    /// let hits = Response.Binomial(ReadOnlySpan [| 3 |], 4)
    /// batch.Observe("hits", Binomial(batch.Retain "p"), hits)
    /// let updated = batch.Update()
    /// if not updated.UpdateDiagnostics.RefitRecommended then
    ///     printfn "%g" (updated["p"].Summary().Mean)
    /// </code>
    /// </example>
    public UpdateModel BeginUpdate() => new(this);

    /// <summary>Applies an incremental log likelihood or log importance ratio to each joint draw.</summary>
    /// <remarks>
    /// Supply only the increment. For example, a ratio of two contributes ln(2) to a draw's log weight.
    /// The weights are normalized across draws. Smoothing can reduce the influence of extreme ratios.
    /// Negative infinity excludes a draw. NaN and positive infinity are invalid.
    /// </remarks>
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
        var sum = AddLogWeight(Importance?.Raw[chain * Draws + draw] ?? 0, increment);
        if (double.IsNaN(sum) || double.IsPositiveInfinity(sum))
        {
            throw new ArithmeticException($"Invalid log weight at chain {chain}, draw {draw}.");
        }

        return sum;
    }

    // Preserve explicit exclusions. Mark overflow as invalid so the caller can check the distribution inputs first.
    internal static double AddLogWeight(double previous, double increment)
    {
        var sum = previous + increment;
        return double.IsNegativeInfinity(sum) && double.IsFinite(previous) && double.IsFinite(increment)
            ? double.NaN : sum;
    }
}
