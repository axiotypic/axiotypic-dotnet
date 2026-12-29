// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Least-squares estimates and classical inference for independent Gaussian errors of common variance.</summary>
/// <remarks>
/// See section 2.2 of <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see> for the estimates, their
/// covariance and the residual variance.
/// </remarks>
/// <example>
/// In F#, name the intercept explicitly. The line through these three points has intercept 2 and
/// slope 1. Leaving the intercept out forces the fitted line through the origin, changing its slope.
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.Statistics.Modeling
/// open Axiotypic.Statistics.Regression
/// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
///
/// let x = Series.Create([| 1.; 2.; 3. |], name = "x")
/// let y = Series.Create([| 3.; 4.; 5. |], name = "score")
/// let fit spec = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
/// let line = Gaussian(y).On(Intercept + Effect x) |&gt; fit
/// let throughZero = Gaussian(y).On(x) |&gt; fit
/// let slope = line.Coefficients[1]              // 1
/// let constrained = throughZero.Coefficients[0] // 13/7
/// </code>
/// </example>
public sealed partial class GaussianFit : RegressionFit
{
    private readonly LeastSquaresResult? _solution;
    private readonly double[]? _restored;
    private readonly Lazy<RegressionRounding> _rounding;
    private readonly Lazy<RegressionRounding> _roundingLimit;

    internal GaussianFit(RegressionSpec spec, LeastSquaresResult solution) : base(spec, 0)
    {
        _solution = solution;
        State = GaussianState.From(solution);
        _rounding = new(MeasureRounding);
        _roundingLimit = new(LimitRounding);
        Coefficients = Schema.BindCoefficients(solution.Coefficients);
        if (spec.Offset is { } offset)
        {
            _restored = new double[ObservationCount];
            for (var i = 0; i < ObservationCount; i++)
            {
                _restored[i] = Restore(solution.FittedValues[i], spec.Design.RowSpan(i), offset, i);
            }
        }
    }

    internal GaussianFit(FitSummary summary, GaussianState state) : base(summary)
    {
        State = state;
        _rounding = new(MeasureRounding);
        _roundingLimit = new(LimitRounding);
        Coefficients = Schema.BindCoefficients(state.Coefficients.Span);
    }

    // The solution has one value for each training row. Only comparisons with another fit need it.
    internal LeastSquaresResult Solution => _solution ?? throw TrainingDataRequired;
    internal GaussianState State { get; }

    /// <summary>Whether residual degrees of freedom are available to estimate the variance.</summary>
    public bool HasResidualVariance => DegreesOfFreedom > 0;

    /// <summary>Gets the estimates bound to the original coefficient order.</summary>
    public override CoefficientVector Coefficients { get; }
    /// <summary>Gets the number of identifiable columns in the full-rank fit.</summary>
    public override int Rank => State.Coefficients.Length;
    /// <summary>Gets the fitted means including the known offsets.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public override ReadOnlySpan<double> FittedValues => _restored is null ? Solution.FittedValues : _restored;
    /// <summary>Gets the solver residuals before rounding the restored means.</summary>
    /// <exception cref="InvalidOperationException"><see cref="RegressionFit.HasTrainingRows"/> is false.</exception>
    public override ReadOnlySpan<double> Residuals => Solution.Residuals;
    /// <summary>Gets the sum of squared residuals, also the Gaussian residual deviance.</summary>
    /// <remarks>Squaring prevents errors of opposite signs from canceling and emphasizes large errors.</remarks>
    public double ResidualSumOfSquares => State.ResidualSumOfSquares;
    /// <inheritdoc/>
    public override double Deviance => ResidualSumOfSquares;
    /// <summary>Gets the estimated noise in response units, or NaN without residual degrees of freedom.</summary>
    public double ResidualStandardDeviation => State.ResidualStandardDeviation;
    /// <summary>Gets the unbiased estimate of the error variance, or NaN for a saturated model.</summary>
    /// <remarks>
    /// Divide the residual sum of squares by the number of rows minus the rank. Estimating the coefficients
    /// uses one degree of freedom per independent column. A saturated model uses all of them.
    /// </remarks>
    public double ResidualVariance => State.ResidualVariance;

    internal double LogResidualNorm => State.LogResidualNorm;
    internal bool IsExact => double.IsNegativeInfinity(LogResidualNorm);

    /// <summary>Gets the coefficient covariance in schema order, all NaN for a saturated model.</summary>
    public override ReadOnlyTensorSpan<double> Covariance => new(State.Covariance.Span, [Rank, Rank]);

    /// <summary>Gets R² for the response after removing any offset. Zero total variation gives NaN.</summary>
    /// <remarks>
    /// <para>
    /// R² is one minus the residual sum of squares divided by the total sum of squares. With an intercept,
    /// measure the total around the adjusted mean. Without an intercept, measure it around zero. A constant
    /// nonzero response therefore has positive total sum of squares in a model without an intercept.
    /// </para>
    /// See section 2.4.4 of <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see>. Without an intercept, the
    /// rule is that of <c>summary.lm</c> in the
    /// <see href="https://cran.r-project.org/doc/manuals/r-release/fullrefman.pdf">R reference manual (2026)</see>.
    /// </remarks>
    public double RSquared => State.Slopes is { } slopes ? slopes.RSquared : IsExact ? double.NaN : 0;

    /// <summary>Gets the maximized Gaussian log likelihood, unbounded for a perfect fit.</summary>
    /// <remarks>
    /// This is equation 2.5 of <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see>. Its variance is the
    /// residual sum of squares divided by the number of rows, not <see cref="ResidualVariance"/>.
    /// </remarks>
    public override double LogLikelihood => State.LogLikelihood;

    /// <summary>Gets the joint test of all slopes against zero. Absent for exact fits or without slopes or residual degrees of freedom.</summary>
    /// <remarks>
    /// It can have a result for a fit that <see cref="WaldTest"/> refuses because of rounding. The statistic is then so large
    /// that the p-value is negligible or nearly right. The statistic itself can be too small.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Rounding could change the p-value.</exception>
    public FTestResult? OverallTest
    {
        get
        {
            if (State.Slopes is not { } slopes || !HasResidualVariance || IsExact)
            {
                return null;
            }

            var test = FTest(slopes.FStatistic, slopes.Predictor.Slopes.Length);
            return IsReliable(test, _roundingLimit.Value) || IsReliable(test, _rounding.Value) ? test
                : throw new InvalidOperationException(LostGaussianDigits);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A model with only an intercept predicts from its coefficient, which is rounded. If an offset cancels nearly all of the
    /// coefficient, the prediction can be mostly rounding error. <see cref="FittedValues"/> does not have this error.
    /// </remarks>
    public override double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RegressionSpec.ValidateRows(Schema, Summary.IsLogExposure, rows, offset);
        if (State.Slopes?.Predictor is not { } model)
        {
            return RegressionSpec.PredictMean(rows, Coefficients, Summary.Link, offset);
        }

        var means = new double[rows.RowCount];
        for (var i = 0; i < means.Length; i++)
        {
            var row = rows.RowSpan(i);
            means[i] = row.Contains(double.NaN) ? double.NaN
                : Restore(model.Predict(model.HasIntercept ? row[1..] : row), row, offset, i);
        }

        return means;
    }

    private double Restore(double fitted, ReadOnlySpan<double> entries, Offset? offset, int row)
    {
        var mean = fitted;
        if (offset is not null && State.Slopes is { Predictor: var model })
        {
            mean = model.AddOffset(fitted, model.HasIntercept ? entries[1..] : entries, offset.Values[row]);
        }
        else if (offset is not null)
        {
            // An intercept alone has no weights, but the solver kept what rounding took from it. That matters only if the
            // offset cancels most of the intercept.
            mean += offset.Values[row];
            mean += Math.Abs(fitted) > 2 * Math.Abs(mean) ? Solution.MeanRounding : 0;
        }

        if (!double.IsFinite(mean) && !(offset is not null && double.IsNaN(offset.Values[row])))
        {
            throw new OverflowException($"The fitted mean overflowed at row {row}.");
        }

        return mean;
    }
}
