// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    private PredictionLayout? _predictionLayout;

    /// <summary>Declares a future outcome with a prediction mapping for each varying block.</summary>
    /// <remarks>
    /// Call PredictExpectedResponseWithNewGroups for conditional means or Simulate for replicated observations.
    /// One new deviation vector is shared by matching keys within each fitted effect and joint draw.
    /// <para>
    /// The mappings take the place of <see cref="RegressionOutcomeOptions.Varying"/>, so this method does not take a
    /// <see cref="RegressionOutcomeOptions"/>. It has no additional predictor.
    /// </para>
    /// </remarks>
    public void OutcomeWithNewGroups(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<PredictiveGroup> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (varying.IsEmpty || varying.Length != spec.Varying.Count)
        {
            throw new ArgumentException("Supply one prediction mapping per varying block.", nameof(varying));
        }

        var layout = new PredictionLayout(_predictionLayout);
        var effects = new GroupEffect[varying.Length];
        for (var i = 0; i < varying.Length; i++)
        {
            var mapping = varying[i];
            if (mapping is null || mapping.Effect.Block != spec.Varying[i] || mapping.Effect.Contribution.Owner != _owner)
            {
                throw new ArgumentException($"Mismatched model or block at position {i}.", nameof(varying));
            }

            effects[i] = mapping.Bind(layout, varying[..i], nameof(varying));
        }

        RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, null, effects,
            RegressionNames.Arguments, useDrawStream: true);
        _predictionLayout = layout;
    }

    /// <summary>Draws deviations for new groups and returns conditional means without observation noise.</summary>
    /// <remarks>
    /// The result for a new group can change with the seed. Each mean conditions on a
    /// simulated group effect. Use repeated draws to average over groups. For a nonlinear
    /// link, setting the deviation to zero generally gives a different prediction.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    public Predictions PredictExpectedResponseWithNewGroups(ParameterDraws source, ulong seed,
        CancellationToken cancellationToken = default)
        => Compile().PredictExpectedResponseWithNewGroups(source, seed, cancellationToken);
}
