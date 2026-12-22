// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modelling;

namespace Axiotypic.Bayesian;

/// <summary>Differentiable versions of the modelling operations for regression.</summary>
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

    /// <summary>Builds the population mean for the training rows with the training offsets.</summary>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.PredictMean(spec.Design, coefficients, spec.Offset);
    }

    /// <summary>Builds a mean or probability for prediction rows, using only the supplied prediction offsets.</summary>
    public static Expr PredictMean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null)
        => spec.PredictMean(rows, coefficients, offset, null);

    /// <summary>Conditions training means on the declared group deviations.</summary>
    public static Expr PredictMean(this RegressionSpec spec, CoefficientExpr coefficients, ReadOnlySpan<GroupEffect> varying)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.PredictMean(spec.Design, coefficients, spec.Offset, null, varying, training: true);
    }

    /// <summary>Conditions predictions on fitted groups mapped to the new local designs.</summary>
    public static Expr PredictMean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, Offset? offset = null) =>
        spec.PredictMean(rows, coefficients, offset, null, varying);

    internal static Expr PredictMean(this RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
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
        if (varying.IsEmpty)
        {
            spec.ValidatePrediction(rows, offset);
        }
        else
        {
            spec.ValidatePopulationRows(rows, offset);
            additionalPredictor = GroupEffect.Combine(spec, rows, coefficients, varying, training);
        }

        var linear = Functions.Dot(rows, coefficients);
        if (additionalPredictor is not null)
        {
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
