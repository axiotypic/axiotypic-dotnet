// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Reweighted joint draws. Original sampler statistics stay on the original fit.</summary>
/// <remarks>
/// Use the normalized weights when summarizing these draws. For example, values 2 and
/// 6 with weights 0.75 and 0.25 have mean 3. An ordinary average would give 4.
/// <see cref="VariableDraws.Mean()"/> and <see cref="VariableDraws.Summary(int, double)"/> account for the
/// weights. Check <see cref="UpdateDiagnostics"/> before interpreting the result.
/// </remarks>
public sealed partial class UpdatedPosterior : ParameterDraws
{
    internal UpdatedPosterior(ParameterDraws source, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        double[] raw, ulong seed, bool smooth, CancellationToken token, UpdatePlan? plan = null)
        : this(source, variables, parameters, new ImportanceWeights(raw, source, smooth, token), seed, plan)
    {
    }

    internal UpdatedPosterior(PriorDraws prior, ImportanceWeights weights)
        : this(prior, prior.Variables.ToArray(), prior.Parameters, weights, prior.Seed, null)
    {
    }

    private UpdatedPosterior(ParameterDraws source, VariableDraws[] variables, IReadOnlyList<ModelParameter> parameters,
        ImportanceWeights weights, ulong seed, UpdatePlan? plan)
        : base(source.Seed, variables, parameters, weights, source)
    {
        // Moves need this exact update, even when it only added parameters. Prediction can also use descendants.
        UpdateId = plan?.DensityId;
        if (plan?.EvidenceId is { } evidence)
        {
            AppliedUpdates = AppliedUpdates.Push(evidence);
        }

        OriginalFit = source.GetOriginalFit();
        UpdateDiagnostics = new(checked(source.UpdateCount + 1), Importance!.OriginalDraws, source.Draws, Draws, seed, Importance.Check)
        {
            EarlierWeightFailure = source switch
            {
                // Moves that leave the draws in place repair nothing. The draws are still copies chosen by the failed weights.
                ResampledPosterior { MoveDiagnostics: null or { LeftDrawsInPlace: true } } copies =>
                    copies.UpdateDiagnostics.RefitRecommended,
                ResampledPosterior moved => moved.UpdateDiagnostics.EarlierWeightFailure,
                UpdatedPosterior previous => previous.UpdateDiagnostics.EarlierWeightFailure,
                _ => false,
            },
        };
    }

    private UpdatedPosterior(UpdatedPosterior source, VariableDraws[] variables)
        : base(source.Seed, variables, source.Parameters, source.Importance, source)
    {
        UpdateId = source.UpdateId;
        OriginalFit = source.OriginalFit;
        UpdateDiagnostics = source.UpdateDiagnostics;
    }

    internal object? UpdateId { get; }

    /// <summary>Gets the original NUTS posterior, or null when starting from prior draws and for draws from a file.</summary>
    public Posterior? OriginalFit { get; }
    /// <summary>Gets diagnostics for the latest update.</summary>
    public UpdateDiagnostics UpdateDiagnostics { get; }
    /// <summary>Borrows accumulated unsmoothed log ratios in [chain, draw] order for sequential updating.</summary>
    /// <remarks>
    /// The view does not copy. To keep a copy, call <c>FlattenTo</c> or <c>CopyTo</c> on it.
    /// <see cref="DrawSet.ToWeightArray"/> copies the normalized weights, which estimates use.
    /// </remarks>
    public ReadOnlyTensorSpan<double> RawLogWeights() => new(Importance!.Raw, [Chains, Draws]);

    /// <summary>Keeps selected variables with unchanged weights and joint draw indices.</summary>
    public UpdatedPosterior Keep(params string[] names)
        => new(this, Select(names));
}
