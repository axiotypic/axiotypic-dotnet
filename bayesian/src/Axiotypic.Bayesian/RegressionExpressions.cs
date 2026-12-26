// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Differentiable versions of the modeling operations for regression.</summary>
/// <remarks>
/// Every <c>PredictMean</c> overload applies the inverse link after adding the offset, group effects and any
/// additional predictor. The result is a Gaussian mean, an expected Poisson count including exposure, or a binomial
/// probability per trial. For a registered binomial response, <see cref="Model.PredictExpected"/> gives the
/// expected number of successes at each draw and <see cref="Model.Simulate"/> draws a count.
/// </remarks>
public static class RegressionExpressions
{
    /// <summary>Evaluates all rows of Lβ in the contrast's label order.</summary>
    public static Expr Evaluate(this Contrast contrast, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (contrast.Schema != coefficients.Schema)
        {
            throw new ArgumentException("The coefficients belong to a different schema.", nameof(coefficients));
        }

        return Functions.Dot(contrast.AsTensorSpan(), coefficients.Values);
    }

    /// <summary>Builds training means with the original offsets.</summary>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Mean(spec.Design, coefficients, spec.Offset, null, [], training: true);
    }

    /// <summary>Builds training means with additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(additionalPredictor);
        return spec.Mean(spec.Design, coefficients, spec.Offset, additionalPredictor, [], training: true);
    }

    /// <summary>Builds training means conditional on the supplied group effects.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, IReadOnlyList<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(varying);
        return spec.Mean(spec.Design, coefficients, spec.Offset, null, [.. varying], training: true);
    }

    /// <summary>Builds training means given group effects and additional deviations.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">One group effect for each varying block of the specification, in the same order.</param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, Expr additionalPredictor,
        IReadOnlyList<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(additionalPredictor);
        ArgumentNullException.ThrowIfNull(varying);
        return spec.Mean(spec.Design, coefficients, spec.Offset, additionalPredictor, [.. varying], training: true);
    }

    /// <summary>Builds means for new rows using only the supplied prediction offsets.</summary>
    /// <param name="spec">The training specification.</param>
    /// <param name="rows">The new rows, encoded with the training schema.</param>
    /// <param name="coefficients">The coefficients of the design.</param>
    /// <param name="offset">The offsets of the new rows. Supply them only if training used the same kind of offset.</param>
    /// <param name="additionalPredictor">
    /// Deviations of your own to add to the linear predictor, common to all rows or with one value per row.
    /// </param>
    /// <param name="varying">
    /// One fitted group effect for each varying block of the specification, in the same order. Map each to the new rows
    /// with <see cref="GroupEffect.ForRows"/>. Omit it if there are no blocks.
    /// </param>
    /// <returns>One value per row. For binomial data this is the probability of success per trial.</returns>
    /// <exception cref="ArgumentException">An argument does not fit the specification or the rows.</exception>
    /// <exception cref="InvalidOperationException">The specification has varying blocks, but no group effects.</exception>
    public static Expr PredictMean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        spec.Mean(rows, coefficients, offset, additionalPredictor, [.. varying ?? []]);

    internal static Expr Mean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, Expr? additionalPredictor, ReadOnlySpan<GroupEffect> varying = default, bool training = false)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(rows);
        var predictor = spec.LinearPredictor(rows, coefficients, offset, additionalPredictor, varying, training);
        return spec.Link switch
        {
            Link.Logit => Functions.Logistic(predictor),
            Link.Log => Functions.Exp(predictor),
            _ => predictor,
        };
    }

    internal static Expr LinearPredictor(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset, Expr? additionalPredictor = null, ReadOnlySpan<GroupEffect> varying = default, bool training = false)
    {
        Expr? effects = null;
        if (varying.IsEmpty)
        {
            spec.ValidatePrediction(rows, offset);
        }
        else
        {
            spec.ValidatePopulationRows(rows, offset);
            effects = GroupEffect.Combine(spec, rows, coefficients, varying, training);
        }

        var linear = Functions.Dot(rows, coefficients);
        if (effects is not null)
        {
            linear += effects;
        }

        if (additionalPredictor is not null)
        {
            // A constant has no owner. The caller checks the owner of the coefficients.
            if (additionalPredictor.Owner is not null && additionalPredictor.Owner != coefficients.Values.Owner)
            {
                throw new ArgumentException("Use deviations from the model of the coefficients.", nameof(additionalPredictor));
            }

            if (additionalPredictor.Length != 1 && additionalPredictor.Length != rows.RowCount)
            {
                throw new ArgumentException("Supply a common deviation or one per row.", nameof(additionalPredictor));
            }

            linear += additionalPredictor;
        }

        if (offset is null)
        {
            return linear;
        }

        var index = offset.Values.IndexOf(double.NaN);
        if (index >= 0)
        {
            throw new ArgumentException($"Missing '{offset.Name}' at row {index}.", nameof(offset));
        }

        return linear + Expr.Constant(offset.Values);
    }
}
