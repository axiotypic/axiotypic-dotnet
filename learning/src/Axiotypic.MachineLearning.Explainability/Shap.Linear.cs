// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public static partial class Shap
{
    /// <summary>Calculates exact Shapley values from the slopes of least squares or ridge regression.</summary>
    /// <param name="model">The fitted regression, optionally preceded by its fitted standardizer.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows on the original input scale.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between batches and while computing contributions.</param>
    /// <remarks>
    /// Each column contributes its slope times the difference from its reference mean on the fitted scale.
    /// A group's contribution is the sum for its columns. The call borrows both matrices and the groups.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group or limit is invalid.</exception>
    /// <exception cref="NotSupportedException">An unsupported model, or a request beyond a size limit.</exception>
    /// <exception cref="ArithmeticException">A transformed value, prediction or contribution is nonfinite.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult Linear(IRegressionModel model, Tensor<double> reference, Tensor<double> rows,
        int[][]? groups = null, ShapLimits? limits = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        // A saved pipeline can be loaded with the interface as its type argument.
        (IRegressionModel fit, FittedStandardizer? standardizer) = model switch
        {
            FittedPipeline<OrdinaryLeastSquaresRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<RidgeRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<IRegressionModel> p => (p.Model, p.Standardizer),
            FittedPipeline<RegressionModel> p => (p.Model, p.Standardizer),
            _ => (model, null),
        };
        ReadOnlySpan<double> slopes = fit switch
        {
            OrdinaryLeastSquaresRegressionModel leastSquares => leastSquares.Slopes,
            RidgeRegressionModel ridge => ridge.Slopes,
            _ => throw new NotSupportedException("Linear requires a least squares or ridge regression."),
        };

        return Explain(new ShapPredictor(fit), reference, rows, groups, limits, ShapMethod.Linear,
            slopes, standardizer, cancellationToken);
    }

    /// <summary>Calculates exact Shapley values from a fitted logistic regression on the log-odds scale.</summary>
    /// <param name="model">The fitted logistic regression, optionally preceded by its fitted standardizer.</param>
    /// <param name="reference">Nonempty matrix of equally weighted reference rows on the original input scale.</param>
    /// <param name="rows">Nonempty matrix of rows to explain, with the same columns in the same order.</param>
    /// <param name="output">Use <see cref="ShapOutput.LogOdds"/>. For probability see <see cref="ExactBinary"/>.</param>
    /// <param name="groups">A partition of the zero-based column indices, or null for one input per column.</param>
    /// <param name="limits">Work and storage limits and an optional progress monitor, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked between batches and while computing contributions.</param>
    /// <remarks>
    /// The starting value is the mean of the reference log odds for the positive label. The decision threshold
    /// has no effect. The call borrows both matrices and the groups.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model or either matrix is null.</exception>
    /// <exception cref="ArgumentException">A shape, feature, group, limit or output scale is invalid.</exception>
    /// <exception cref="NotSupportedException">An unsupported model, or a request beyond a size limit.</exception>
    /// <exception cref="ArithmeticException">A transformed value, log odds or contribution is nonfinite.</exception>
    /// <exception cref="InvalidOperationException">The progress monitor already belongs to an explanation.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the calculation.</exception>
    public static ShapResult LinearBinary(IBinaryClassificationModel model, Tensor<double> reference,
        Tensor<double> rows, ShapOutput output, int[][]? groups = null, ShapLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (output != ShapOutput.LogOdds)
        {
            throw new ArgumentOutOfRangeException(nameof(output), "LinearBinary requires log odds.");
        }

        (IBinaryClassificationModel fit, FittedStandardizer? standardizer) = model switch
        {
            FittedClassificationPipeline<LogisticClassificationModel> p => (p.Model, p.Standardizer),
            FittedClassificationPipeline<IBinaryClassificationModel> p => (p.Model, p.Standardizer),
            FittedClassificationPipeline<BinaryClassificationModel> p => (p.Model, p.Standardizer),
            _ => (model, null),
        };
        if (fit is not LogisticClassificationModel logistic)
        {
            throw new NotSupportedException("LinearBinary requires a logistic regression.");
        }

        return Explain(new ShapPredictor(fit, output), reference, rows, groups, limits, ShapMethod.Linear,
            logistic.Slopes, standardizer, cancellationToken);
    }
}
