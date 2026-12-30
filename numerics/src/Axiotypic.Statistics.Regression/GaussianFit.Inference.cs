// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed partial class GaussianFit
{
    // The predictors are the usual cause. The last sentences are for a fit in which they are not.
    internal const string LostGaussianDigits = LostDigits + " If neither is the case, subtract an origin from the response. " +
        "If the response is not far from zero either, the model fits it almost exactly.";

    // An overall test with a smaller p-value than this rejects at any level in use.
    private const double NegligiblePValue = 1e-10;

    /// <summary>A change of an estimate that is negligible in a refit, in standard errors of the refit.</summary>
    /// <remarks>It is small, because the standard error of a bootstrap can be far smaller than that of one refit.</remarks>
    internal const double SmallError = LargestMovement / 100;

    internal double Movement => _rounding.Value.Movement;

    /// <summary>Gets how rounding could change the fit.</summary>
    internal RegressionRounding Rounding => _rounding.Value;

    /// <summary>Whether the solver keeps a second number for each weight, because one lost too many digits.</summary>
    internal bool IsCorrected => State.Slopes is { } slopes && RegressionRounding.IsCorrected(slopes.Predictor.Estimates);

    /// <summary>Gets the coefficients that the solver had before a correction, with one number for each.</summary>
    internal CoefficientVector GetFirstCoefficients()
    {
        if (!IsCorrected || State.Slopes?.Predictor is not { } model)
        {
            return Coefficients;
        }

        var (_, weights, _, origin, exponent) = model.Estimates;
        return new(Schema, LeastSquares.RestoreCoefficients(weights, null, origin, exponent, model.HasIntercept, model.Origins,
            model.Exponents));
    }

    /// <summary>Whether the residuals have the digits that the response lost when the offsets were subtracted.</summary>
    internal bool KeepsOffsets => Specification.Offset is not null && Solution.IsComplete;

    /// <summary>Whether a response that is made from the fitted means could lose too many of their digits.</summary>
    /// <remarks>
    /// <para>
    /// Rounding each mean to a double adds an error to the model that the response comes from. The error is the same in every
    /// such response, and part of it can look like a term of a larger model. Its length, in residual standard deviations,
    /// limits what it does to a test. At <see cref="RegressionFit.LargestMovement"/>, no p-value of an F test with normal noise
    /// changes by more than 2.5e-5. A permutation test has no such bound, because far smaller errors can break its ties. It
    /// uses <see cref="StatisticTies.LargestPermutationError"/>.
    /// </para>
    /// <para>
    /// <see cref="Movement"/> does not measure this. With an intercept, the solver subtracts an origin from the response, so the
    /// weights stay small however large the response is. It does not count the offsets either.
    /// </para>
    /// </remarks>
    internal bool LosesMeans => !(GetMeanRounding(Sigma) <= LargestMovement);

    /// <summary>Gets a length that the rounding error of the fitted means cannot exceed in a response that is made from them.</summary>
    /// <param name="unit">The residual standard deviation in which to measure it.</param>
    internal double GetMeanRounding(Scaled unit)
    {
        // The solver rounds each fitted value once. An offset adds two roundings, in the mean and in the response less the
        // offset. The rounding of the response itself has no fixed sign, so it only adds noise, which is far smaller.
        var length = GetLength(Solution.FittedValues, unit);
        if (Specification.Offset is not null)
        {
            length = 2 * length + GetLength(FittedValues, unit);
        }

        return length * UnitRoundoff;
    }

    private static double GetLength(ReadOnlySpan<double> values, Scaled unit) => ScaledNorm.Measure(values).Ratio(unit);

    /// <summary>Gets numbers that those of <see cref="Rounding"/> cannot exceed, in far less time.</summary>
    internal RegressionRounding RoundingLimit => _roundingLimit.Value;

    private RegressionRounding LimitRounding()
    {
        if (IsExact || State.Slopes is not { } slopes)
        {
            return Rounding;
        }

        // The solver divides each predictor by a power of two that leaves no value of two or more.
        var lengths = new Scaled[Rank];
        Array.Fill(lengths, new Scaled(2 * Math.Sqrt(ObservationCount), 0));
        return Measure(slopes, lengths);
    }

    private RegressionRounding MeasureRounding()
    {
        if (IsExact)
        {
            // The rounded coefficients give every response exactly, so they are the least-squares solution.
            return default;
        }

        if (State.Slopes is not { } slopes)
        {
            // The design is a column of ones.
            var movement = Math.Abs(new Scaled(Coefficients[0], 0).Ratio(Sigma)) * Math.Sqrt(ObservationCount) * UnitRoundoff;
            return new(movement, 0);
        }

        return MeasureColumns(slopes) is { } lengths ? Measure(slopes, lengths)
            : new(double.PositiveInfinity, double.PositiveInfinity);
    }

    /// <summary>Gets the factor of <see cref="Rounding"/> from the design alone.</summary>
    /// <remarks>An exact fit has no rounding, but fits of the same design to other responses can have it.</remarks>
    internal double GetDesignFactor()
    {
        return State.Slopes is not { } slopes ? UnitRoundoff
            : MeasureColumns(slopes) is { } lengths ? RegressionRounding.GetFactorChange(lengths, slopes.Factor.Span)
            : double.PositiveInfinity;
    }

    // Gets the length of each column of the design that the solver used, or null if the covariance factor is singular.
    private Scaled[]? MeasureColumns(GaussianSlopes slopes)
    {
        // The covariance factor is P R⁻¹ for the QR factorization A P = Q R of the design that the solver used. Its inverse is
        // R Pᵀ, whose columns have the lengths of those of A. A loaded fit has no rows, and this gives it the same result.
        var p = Rank;
        var factor = LuFactorization.Create(new ReadOnlyTensorSpan<double>(slopes.Factor.Span, [p, p]));
        if (factor.HasZeroPivot)
        {
            return null;
        }

        var inverse = factor.GetInverse();
        var lengths = new Scaled[p];
        for (var j = 0; j < p; j++)
        {
            var norm = new ScaledNorm();
            for (var i = 0; i < p; i++)
            {
                norm.Add(new Scaled(inverse[i, j], 0).Normalize());
            }

            lengths[j] = norm.Length;
        }

        return lengths;
    }

    private RegressionRounding Measure(GaussianSlopes slopes, Scaled[] lengths) => RegressionRounding.Measure(
        slopes.Predictor.Estimates, lengths, slopes.Factor.Span, State.ResidualNorm, DegreesOfFreedom);

    /// <summary>Gets whether rounding leaves the p-value of the overall test nearly right, or negligible.</summary>
    private bool IsReliable(FTestResult test, RegressionRounding rounding)
    {
        // The solver corrects its first solution once. In simulations, the error that is left was at most three times this
        // part of the first error, which comes from the coefficients and from the residuals.
        double freedom = DegreesOfFreedom;
        var movement = rounding.Movement +
            4 * rounding.Factor * (rounding.Movement + rounding.Factor * Math.Sqrt(freedom));
        if (movement <= LargestMovement)
        {
            return true;
        }

        // The movement can change the length of the fitted values either way, but it can only make the residuals longer.
        var restrictions = test.NumeratorDegreesOfFreedom;
        var length = Math.Sqrt(test.Statistic * restrictions);
        var shortest = Math.Max(0, length - movement);
        var largest = FTest(shortest * shortest / restrictions, restrictions).PValue;
        if (largest <= NegligiblePValue)
        {
            return true;
        }

        var residual = 1 - movement * movement / freedom;
        var longest = length + movement;
        var smallest = residual > 0 ? FTest(longest * longest / restrictions / residual, restrictions).PValue : 0;
        return largest - smallest <= LargestMovement * test.PValue;
    }

    internal override double[] EstimateDifferences(Contrast? contrast, ReadOnlySpan<double> origins, Span<double> errors)
    {
        errors.Clear();
        if (State.Slopes is not { } slopes)
        {
            return EstimateMeanDifferences(contrast, origins, errors);
        }

        var p = Rank;
        var model = slopes.Predictor;
        var (error, takesStep) = LimitEstimateError();
        var step = takesStep ? GetNextStep(slopes) : new double[p];
        var missed = HasResidualVariance ? null : FitMissedPart(slopes.Predictor);
        var unit = new double[p];
        var scaled = new Scaled[p];
        var combined = new double[p];
        var differences = new double[origins.Length];
        for (var i = 0; i < differences.Length; i++)
        {
            Array.Clear(unit);
            unit[contrast is null ? i : 0] = 1;
            var weights = contrast is null ? unit : contrast.RowSpan(i);
            MultipleLinearRegressionResult.ScaleWeights(weights, scaled, model.Origins, model.Exponents, Sigma,
                model.HasIntercept);
            Array.Clear(combined);
            var correction = 0.0;
            if (error != 0)
            {
                var isLarge = false;
                for (var j = 0; j < p; j++)
                {
                    if (scaled[j].Value != 0)
                    {
                        correction += new Scaled(scaled[j].Value * step[j], scaled[j].Exponent).Restore();
                        PinnedPrimitives.MultiplyAdd(slopes.Factor.Span.Slice(j * p, p), scaled[j].Value, combined, combined);
                        isLarge |= scaled[j].Exponent != 0;
                    }
                }

                // A weight can be outside the range of a double although its product with the factor is not.
                if (isLarge || !double.IsFinite(PinnedPrimitives.Sum(combined)))
                {
                    MultipleLinearRegressionResult.ApplyCovarianceFactor(weights, combined, slopes.Factor.Span, model.Origins,
                        model.Exponents, Sigma, model.HasIntercept);
                }
            }

            // The length of the combined rows is the standard error of the estimate.
            errors[i] = missed is null ? error * RobustInference.Length(combined) : 2 * Math.Abs(Evaluate(missed, weights));
            differences[i] = Evaluate(model, weights, origins[i]) + correction;
        }

        return differences;
    }

    // A fit with as many coefficients as rows passes through every response. So what is left at the rows is only rounding, and a
    // fit to that shows how far rounding moved each coefficient.
    private MultipleLinearRegressionPredictor FitMissedPart(MultipleLinearRegressionPredictor model)
    {
        var values = ((GaussianResponse)Specification.Response).Values;
        var offsets = Specification.Offset is { } offset ? offset.Values : default;
        var missed = new double[values.Length];
        for (var i = 0; i < missed.Length; i++)
        {
            var (value, removed) = offsets.IsEmpty ? (values[i], 0) : GeneralizedLinearModel.SubtractOffset(values[i], offsets[i]);
            missed[i] = removed - Evaluate(model, Specification.Design.RowSpan(i), value);
        }

        var spec = new RegressionSpec(Specification.Design, Response.Gaussian(missed), Link.Identity);
        var fit = (GaussianFit)GeneralizedLinearModel.FitCore(spec, correct: false, checkColumns: false).GetFitOrThrow();
        return fit.State.Slopes!.Predictor;
    }

    // Without predictors the estimate is a multiple of the mean of the responses less their offsets.
    // A large offset can hide the spread even in a compensated sum. Keep the total exact through the
    // contrast and the subtraction of the origin, then round only the quotient.
    private double[] EstimateMeanDifferences(Contrast? contrast, ReadOnlySpan<double> origins, Span<double> errors)
    {
        var values = ((GaussianResponse)Specification.Response).Values;
        var total = ExactDotProduct.Sum(values, default);
        if (Specification.Offset is { } offset)
        {
            var offsets = ExactDotProduct.Sum(offset.Values, default);
            offsets.Multiply(-1);
            total.Add(offsets);
        }

        var differences = new double[origins.Length];
        for (var i = 0; i < differences.Length; i++)
        {
            var difference = total;
            if (contrast is not null)
            {
                difference.Multiply(contrast.RowSpan(i)[0]);
            }

            difference.AddProduct(-origins[i], values.Length);
            differences[i] = difference.GetSum(values.Length);
            errors[i] = UnitRoundoff * Math.Abs(differences[i]);
        }

        return differences;
    }

    /// <summary>Gets the most that rounding of the weights could change an estimate, in its standard errors.</summary>
    /// <returns>The change, and whether one more step of the solver is needed for it.</returns>
    internal (double Error, bool TakesStep) LimitEstimateError()
    {
        if (IsExact || !HasResidualVariance || State.Slopes is null)
        {
            return default;
        }

        var limit = LimitEstimateError(RoundingLimit);
        return limit.Error <= SmallError ? limit : LimitEstimateError(Rounding);
    }

    private (double Error, bool TakesStep) LimitEstimateError(RegressionRounding rounding)
    {
        // The movement is all that is left after a correction. Otherwise the solver corrects its first solution once. In
        // simulations, the error that is left was at most three times this part of the first error, which comes from the
        // coefficients and from the residuals.
        var (movement, factor) = rounding;
        var root = Math.Sqrt(DegreesOfFreedom);
        var error = IsCorrected ? movement : movement + 4 * factor * (movement + factor * root);

        // One more step takes out most of that. But rounding also changes the step, because it uses the rounded residuals. If the
        // columns nearly depend on each other, that can do more harm than good. The step also adds the digits that the offsets
        // took from the response.
        var next = 4 * factor * (movement + root);
        return next < error || (Specification.Offset is not null && !KeepsOffsets) ? (next, true) : (error, false);
    }

    // What one more correction would add to the weights of the solver, in residual standard deviations. The solution is
    // exact if the columns of the design are orthogonal to the residuals, so this shows what rounding did to the weights.
    private double[] GetNextStep(GaussianSlopes slopes)
    {
        var p = Rank;
        var step = new double[p];
        if (IsExact || !HasResidualVariance)
        {
            // Without residual degrees of freedom there is no factor.
            return step;
        }

        var sigma = Sigma;
        var residuals = Solution.Residuals;
        if (Specification.Offset is { } offset && !KeepsOffsets)
        {
            var response = ((GaussianResponse)Specification.Response).Values;
            var complete = residuals.ToArray();
            for (var i = 0; i < complete.Length; i++)
            {
                complete[i] += GeneralizedLinearModel.SubtractOffset(response[i], offset.Values[i]).Removed;
            }

            residuals = complete;
        }

        var design = Specification.Design;
        var (origins, exponents) = (slopes.Predictor.Origins, slopes.Predictor.Exponents);
        var gradient = new double[p];
        for (var i = 0; i < residuals.Length; i++)
        {
            var residual = new Scaled(residuals[i], 0).Ratio(sigma);
            var row = design.RowSpan(i);
            for (var j = 0; j < p; j++)
            {
                gradient[j] += (Math.ScaleB(row[j], -exponents[j]) - origins[j]) * residual;
            }
        }

        // For the scaled design A and the covariance factor F, the inverse of Aᵀ A is F Fᵀ.
        var factor = slopes.Factor.Span;
        var projected = new double[p];
        for (var j = 0; j < p; j++)
        {
            PinnedPrimitives.MultiplyAdd(factor.Slice(j * p, p), gradient[j], projected, projected);
        }

        for (var j = 0; j < p; j++)
        {
            step[j] = PinnedPrimitives.Dot(factor.Slice(j * p, p), projected);
        }

        return step;
    }

    internal override double GetRoundingNoise(ReadOnlySpan<double> weights) =>
        GetRoundingNoise(weights, ((GaussianResponse)Specification.Response).Values);

    /// <summary>Gets the sizes of the responses whose rounding can separate two samples of the rows.</summary>
    /// <remarks>
    /// A whole number has no rounding. A row with a leverage near 1 has nearly the same weight in every sample that has it, so its
    /// rounding cancels in the difference of two estimates.
    /// </remarks>
    internal double[] GetRoundedSizes()
    {
        var responses = ((GaussianResponse)Specification.Response).Values;
        var offsets = Specification.Offset is { } offset ? offset.Values : default;
        var sizes = new double[responses.Length];
        if (!HasResidualVariance)
        {
            // A saturated fit has leverage one in every row and no covariance factor.
            return sizes;
        }

        var row = new double[Rank];
        for (var i = 0; i < sizes.Length; i++)
        {
            var leverage = 1.0 / sizes.Length;
            if (State.Slopes is { } slopes)
            {
                GetRowOfQ(i, row, slopes);
                leverage = PinnedPrimitives.Dot<double>(row, row);
            }

            sizes[i] = Math.Max(0, 1 - leverage) * (GetSize(responses[i]) + (offsets.IsEmpty ? 0 : GetSize(offsets[i])));
        }

        return sizes;

        static double GetSize(double value) =>
            Math.Abs(value) < 1L << 53 && value == Math.Truncate(value) ? 0 : Math.Abs(value);
    }

    internal double GetRoundingNoise(ReadOnlySpan<double> weights, ReadOnlySpan<double> responses)
    {
        if (!HasResidualVariance)
        {
            return 0;
        }

        // The estimate is a weighted sum of the responses. For the scaled design A, the covariance factor F, and f = l F for
        // the contrast l, the weights are A F f.
        var p = Rank;
        var noise = 0.0;
        if (State.Slopes is not { } slopes)
        {
            foreach (var value in responses)
            {
                noise = double.Hypot(noise, weights[0] / ObservationCount * value);
            }
        }
        else
        {
            var model = slopes.Predictor;
            var factor = new double[p];
            MultipleLinearRegressionResult.ApplyCovarianceFactor(weights, factor, slopes.Factor.Span, model.Origins,
                model.Exponents, new Scaled(1, 0), model.HasIntercept);
            var combined = new double[p];
            for (var j = 0; j < p; j++)
            {
                combined[j] = PinnedPrimitives.Dot(slopes.Factor.Span.Slice(j * p, p), factor);
            }

            for (var i = 0; i < responses.Length; i++)
            {
                noise = double.Hypot(noise, ScaledDot(i, combined, model) * responses[i]);
            }
        }

        // Rounding errors of up to e in size have a standard deviation of about e / √3.
        return UnitRoundoff / Math.Sqrt(3) * noise;
    }

    // Multiplies a row of the design that the solver used by a vector.
    private double ScaledDot(int row, ReadOnlySpan<double> vector, MultipleLinearRegressionPredictor model)
    {
        var values = Specification.Design.RowSpan(row);
        var sum = 0.0;
        for (var j = 0; j < vector.Length; j++)
        {
            sum += (Math.ScaleB(values[j], -model.Exponents[j]) - model.Origins[j]) * vector[j];
        }

        return sum;
    }

    internal override double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor)
    {
        ApplyFactor(weights, factor);
        var estimate = State.Slopes?.Predictor is { } model ? Evaluate(model, weights) : weights[0] * Coefficients[0];
        return double.IsFinite(estimate) ? estimate : throw new OverflowException("Contrast estimate overflowed.");
    }

    private static double Evaluate(MultipleLinearRegressionPredictor model, ReadOnlySpan<double> weights, double subtracted = 0) =>
        model.HasIntercept ? model.Evaluate(weights[1..], weights[0], subtracted) : model.Evaluate(weights, 0, subtracted);

    private void ApplyFactor(ReadOnlySpan<double> weights, Span<double> factor)
    {
        if (State.Slopes is { } slopes)
        {
            var model = slopes.Predictor;
            MultipleLinearRegressionResult.ApplyCovarianceFactor(weights, factor, slopes.Factor.Span, model.Origins,
                model.Exponents, Sigma, model.HasIntercept);
        }
        else
        {
            var weight = new Scaled(weights[0], 0).Normalize();
            var error = State.InterceptStandardError;
            factor[0] = Math.ScaleB(weight.Value * error.Value, weight.Exponent + error.Exponent);
        }
    }

    // With a residual standard deviation of one, the scaled design A and covariance factor F give Q = A F.
    private void GetRowOfQ(int index, Span<double> row, GaussianSlopes slopes)
    {
        var model = slopes.Predictor;
        MultipleLinearRegressionResult.ApplyCovarianceFactor(Specification.Design.RowSpan(index), row, slopes.Factor.Span,
            model.Origins, model.Exponents, new Scaled(1, 0), model.HasIntercept);
    }

    private protected override void ReadScores(Span<double> rows, Span<double> scores, Span<double> sizes,
        Span<double> leverage)
    {
        if (IsExact)
        {
            throw new InvalidOperationException("Every residual is zero, so no method can estimate an error from them.");
        }

        var design = Specification.Design;
        var offset = Specification.Offset;
        var sigma = Sigma;
        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] = Standardize(Solution.Residuals[i]);
            sizes[i] = Math.Abs(scores[i]) + Math.Abs(Standardize(Solution.FittedValues[i])) +
                (offset is null ? 0 : Math.Abs(Standardize(offset.Values[i])));
            var row = rows.Slice(i * Rank, Rank);
            if (State.Slopes is { } slopes)
            {
                GetRowOfQ(i, row, slopes);
            }
            else
            {
                row[0] = design[i, 0] / Math.Sqrt(ObservationCount);
            }
        }

        CorrectScores(rows, scores, leverage);

        double Standardize(double value) => new Scaled(value, 0).Ratio(sigma);
    }

    /// <summary>Takes the rounding of the factorization out of the rows and scores, and writes the leverages.</summary>
    /// <remarks>
    /// Let A be the design that the solver used, and F the covariance factor. If F were exact, the columns of Q = A F would have
    /// a length of one and be at right angles, and QᵀQ would be the identity. The rounding of F grows with the condition number
    /// of A. But whatever F is, the leverage of a row q of Q is q (QᵀQ)⁻¹ qᵀ, and the row that gives the right error with F is
    /// q (QᵀQ)⁻¹. The residuals e are at right angles to the columns, so any part Q (QᵀQ)⁻¹ Qᵀe is a step that the solver left
    /// out. HC3 can multiply it by up to 2²⁶. Each row of Q is right to the last digit or so, because its products are added up
    /// with compensation.
    /// </remarks>
    private void CorrectScores(Span<double> rows, Span<double> scores, Span<double> leverage)
    {
        var p = Rank;
        var products = new double[checked(p * p)];
        Matrix.Gram<double>(new ReadOnlyTensorSpan<double>(rows, [scores.Length, p]), new TensorSpan<double>(products, [p, p]));
        var inverse = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(products, [p, p])).CopyInverse();
        var remaining = new double[p];
        var corrected = new double[p];
        for (var i = 0; i < scores.Length; i++)
        {
            var row = rows.Slice(i * p, p);
            PinnedPrimitives.MultiplyAdd(row, scores[i], remaining, remaining);
            Array.Clear(corrected);
            for (var j = 0; j < p; j++)
            {
                PinnedPrimitives.MultiplyAdd(inverse.AsSpan(j * p, p), row[j], corrected, corrected);
            }

            leverage[i] = PinnedPrimitives.Dot<double>(row, corrected);
            corrected.CopyTo(row);
        }

        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] -= PinnedPrimitives.Dot<double>(rows.Slice(i * p, p), remaining);
        }
    }

    internal override void MeasureTerms(Contrast contrast, ReadOnlySpan<double> scales, Span<Scaled> sizes)
    {
        // Two restrictions need two columns, so there are slopes.
        var slopes = State.Slopes!;
        var model = slopes.Predictor;
        var p = Rank;

        // ApplyFactor moves the weights to the origins of the predictors, which makes the terms and their rounding small.
        // But the caller rounded each weight before that move, so the size of the terms before it counts too. The limit in
        // WaldStatistic allows p roundings for each contrast row. The weights need only one, so divide by p. The first half
        // of each array is for the terms after the move, and the second half is for the terms before it.
        var lengths = new Scaled[2 * p];
        for (var j = 0; j < p; j++)
        {
            var length = GetLength(slopes.Factor.Span.Slice(j * p, p), scales);
            lengths[j] = length;
            lengths[p + j] = new Scaled(length.Value / p, length.Exponent);
        }

        var weights = new Scaled[2 * p];
        for (var i = 0; i < sizes.Length; i++)
        {
            Scale(contrast.RowSpan(i), weights.AsSpan(0, p), model.HasIntercept);
            Scale(contrast.RowSpan(i), weights.AsSpan(p), false);
            sizes[i] = Scaled.SumOfMagnitudes(weights, lengths);
        }

        void Scale(ReadOnlySpan<double> row, Span<Scaled> scaled, bool move) =>
            MultipleLinearRegressionResult.ScaleWeights(row, scaled, model.Origins, model.Exponents, Sigma, move);
    }

    // The residual standard deviation, with its power of two kept apart until the predictor's scale is known.
    internal Scaled Sigma =>
        new(State.ResidualNorm.Value / Math.Sqrt(DegreesOfFreedom), State.ResidualNorm.Exponent);

    // Repeats the solver's own formula for its covariance. ApplyFactor rounds each term before it adds them, so its
    // intercept can differ from the covariance when predictors nearly coincide.
    private protected override int CopyFactorRow(int index, Span<double> row)
    {
        if (State.Slopes is not { } slopes)
        {
            var error = State.InterceptStandardError;
            row[0] = error.Value;
            return error.Exponent;
        }

        var p = row.Length;
        var model = slopes.Predictor;
        var factor = slopes.Factor.Span;
        var (sigma, exponent) = Sigma;
        if (index > 0 || !model.HasIntercept)
        {
            PinnedPrimitives.Multiply(factor.Slice(index * p, p), sigma, row);
        }
        else
        {
            var column = new double[p];
            for (var j = 0; j < p; j++)
            {
                for (var k = 0; k < p; k++)
                {
                    column[k] = factor[k * p + j];
                }

                row[j] = LeastSquares.Difference(factor[j], model.Origins, column) * sigma;
            }
        }

        return exponent - model.Exponents[index];
    }

    /// <summary>Tests one coefficient against zero in the fitted schema's column order.</summary>
    /// <remarks>
    /// Divide the coefficient by its standard error to get the t statistic. The two-sided p-value counts
    /// departures from zero in either direction under the null hypothesis. The index starts at zero.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There are no residual degrees of freedom, or rounding could change the
    /// test.</exception>
    public TTestResult GetCoefficientTest(int index)
    {
        RequireInference();
        if (State.Slopes is not { } slopes)
        {
            return TTest(Contrast.ForColumn(Schema.Columns[index]).EqualTo());
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Rank, nameof(index));
        var statistic = slopes.Statistics.Span[index];
        return new TTestResult
        {
            Estimate = Coefficients[index],
            StandardError = slopes.StandardErrors.Span[index],
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            Statistic = statistic,
            PValue = StudentTInference.GetPValue(statistic, DegreesOfFreedom, AlternativeHypothesis.TwoSided),
        };
    }

    /// <summary>Tests one linear restriction against its specified value.</summary>
    /// <remarks>
    /// The t statistic is the estimate minus the target, divided by the standard error. The confidence interval
    /// is for the estimate itself. With one restriction and positive residual variance, squaring the t statistic
    /// gives the corresponding F statistic.
    /// </remarks>
    /// <exception cref="ArgumentException">Supply one nonzero contrast row from this fit's schema.</exception>
    /// <exception cref="InvalidOperationException">There are no residual degrees of freedom, or rounding could change the
    /// test.</exception>
    public TTestResult TTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        if (hypothesis.Contrast.RowCount != 1 || hypothesis.Contrast.RowSpan(0).IndexOfAnyExcept(0d) < 0)
        {
            throw new ArgumentException("Supply one nonzero contrast row.", nameof(hypothesis));
        }

        var test = Estimate(hypothesis.Contrast, nameof(hypothesis)).Test(0, hypothesis.Target[0]);
        return new TTestResult
        {
            Estimate = test.Estimate,
            StandardError = test.StandardError,
            Statistic = test.Statistic,
            DegreesOfFreedom = DegreesOfFreedom,
            Alternative = AlternativeHypothesis.TwoSided,
            PValue = test.PValue,
        };
    }

    /// <summary>Tests independent linear restrictions jointly with the Gaussian finite-sample F distribution.</summary>
    /// <inheritdoc/>
    public override WaldTestResult WaldTest(LinearHypothesis hypothesis)
    {
        ArgumentNullException.ThrowIfNull(hypothesis);
        RequireFTest();
        var count = hypothesis.Contrast.RowCount;
        var test = FTest(WaldStatistic(hypothesis) / count, count);
        return new(test.Statistic, count, DegreesOfFreedom, test.PValue);
    }

    /// <summary>Tests the additional columns in this fit against a nested reduction with the same observations.</summary>
    /// <remarks>
    /// The null hypothesis sets every added coefficient to zero. The F statistic divides the reduction in
    /// residual sum of squares per added coefficient by the full model's residual variance. A large value
    /// is evidence against the reduction. Call this method on the larger fit.
    /// Pass a fit of a specification derived with Without. Rows, offsets and retained columns must match. The statistic is
    /// equation 2.13 of <see href="https://grodri.github.io/glms/notes/c2.pdf">Rodríguez (2007)</see>.
    /// </remarks>
    /// <exception cref="ArgumentException">The other fit is not a reduction of this one.</exception>
    /// <exception cref="InvalidOperationException">There is no residual variance, a fit was loaded from a file, or rounding could
    /// change the test.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([0d, 1, 2], name: "x");
    /// var y = Series.Create([1d, 4, 4], name: "y");
    /// var spec = Gaussian(y).On(Intercept + x);
    /// var full = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    /// var reduced = spec.Without(full.Schema.Term("x"));
    /// var small = GeneralizedLinearModel.FitGaussian(reduced).GetFitOrThrow();
    /// var test = full.CompareNested(small);
    /// double f = test.Statistic; // (6 - 1.5) / 1.5 = 3
    /// </code>
    /// </example>
    public FTestResult CompareNested(GaussianFit reduced)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        // Without the rows no comparison is possible, whatever the variance is.
        reduced.RequireTrainingData();
        RequireTrainingData();
        RequireFTest();
        var omitted = CheckNested(reduced);
        // Each fit decides by its own residuals whether it needs the digits that the offsets take. The statistic compares the
        // residuals of both, so they need the same response.
        var full = this;
        if (full.KeepsOffsets != reduced.KeepsOffsets)
        {
            (full, reduced) = (full.KeepOffsets(), reduced.KeepOffsets());
        }

        full.RequireDigits(reduced);
        return full.Compare(reduced, omitted);
    }

    private GaussianFit KeepOffsets() => KeepsOffsets ? this
        : (GaussianFit)GeneralizedLinearModel.FitCore(Specification, correct: true, restore: true, checkColumns: false)
            .GetFitOrThrow();

    /// <summary>Makes the same comparison without a check for rounding.</summary>
    /// <remarks>
    /// Use this for simulated responses, after a check of the observed fits. They have the same terms and the same noise, so
    /// rounding moves their statistics as little as the observed one. A few with small residuals would not pass the check, and
    /// without them there is no p-value.
    /// </remarks>
    internal FTestResult CompareSimulated(GaussianFit reduced)
    {
        RequireResidualVariance();
        return Compare(reduced, CheckNested(reduced));
    }

    private FTestResult Compare(GaussianFit reduced, int omitted)
    {
        // Orthogonal projections give RSS(reduced) - RSS(full) = ||e(reduced) - e(full)||².
        // Accumulate the norm directly to avoid subtracting nearly equal sums of squares.
        var ratio = Solution.RelativeResidualDifference(reduced.Solution);
        var scaled = ratio * Math.Sqrt((double)DegreesOfFreedom / omitted);
        return FTest(scaled * scaled, omitted);
    }

    /// <summary>Calculates pointwise t intervals for the conditional means of new rows.</summary>
    /// <remarks>
    /// These bounds describe uncertainty in the average response at the given predictors. Coverage applies
    /// to each row individually. Use <see cref="GetPredictionIntervals"/> for a single new observation.
    /// </remarks>
    /// <param name="rows">New rows encoded with the fitted schema.</param>
    /// <param name="offset">One offset of the training kind per row, or null for a model without offsets.</param>
    /// <param name="level">Coverage strictly between zero and one. The default is 0.95.</param>
    /// <returns>One interval per row, with NaN entries for a missing prediction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside the open interval (0, 1).</exception>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="InvalidOperationException">There are no residual degrees of freedom, or rounding could change the
    /// intervals.</exception>
    /// <example>
    /// Compare the pointwise intervals in F#. Both are centered at 3. The interval for one new score
    /// is wider because it also accounts for the variation of scores around their mean.
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let x = Series.Create([| 0.; 1.; 2. |], name = "x")
    /// let y = Series.Create([| 1.; 4.; 4. |], name = "score")
    /// let spec = Gaussian(y).On(Intercept + Effect x)
    /// let fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow()
    /// let next = DataFrame()
    /// next.Add(Series.Create([| 1. |], name = "x"))
    /// let rows = fit.Schema.Transform next
    /// let average = fit.GetConfidenceIntervals(rows, level = 0.95)[0]
    /// let single = fit.GetPredictionIntervals(rows, level = 0.95)[0]
    /// </code>
    /// </example>
    public FittedInterval[] GetConfidenceIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
        => Intervals(rows, offset, level, observation: false);

    /// <summary>Calculates pointwise t intervals for independent future observations, including residual variance.</summary>
    /// <remarks>
    /// <para>
    /// A future observation varies around its mean. The prediction variance adds the estimated residual
    /// variance to the variance of the estimated mean, so the bounds are usually wider than the confidence
    /// bounds for the mean. The requested coverage applies to each observation individually.
    /// </para>
    /// See page 54 of <see href="https://support.sas.com/documentation/onlinedoc/stat/141/intromod.pdf">SAS Institute (2015)</see>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There are no residual degrees of freedom, or rounding could change the
    /// intervals.</exception>
    /// <param name="rows">New rows encoded with the fitted schema.</param>
    /// <param name="offset">One offset of the training kind per row, or null for a model without offsets.</param>
    /// <param name="level">Coverage strictly between zero and one. The default is 0.95.</param>
    /// <returns>One interval per row, with NaN entries for a missing prediction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside the open interval (0, 1).</exception>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([0d, 1, 2], name: "x");
    /// var y = Series.Create([1d, 4, 4], name: "y");
    /// var fit = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept + x)).GetFitOrThrow();
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([1d], name: "x")];
    /// var rows = fit.Schema.Transform(next);
    /// var average = fit.GetConfidenceIntervals(rows)[0];
    /// var single = fit.GetPredictionIntervals(rows)[0];
    /// // Both means are 3. The standard errors are sqrt(0.5) and sqrt(0.5 + 1.5).
    /// </code>
    /// </example>
    public FittedInterval[] GetPredictionIntervals(DesignMatrix rows, Offset? offset = null, double level = 0.95)
        => Intervals(rows, offset, level, observation: true);

    private FittedInterval[] Intervals(DesignMatrix rows, Offset? offset, double level, bool observation)
    {
        ArgumentNullException.ThrowIfNull(rows);
        RequireInference();
        StudentTInference.ValidateLevel(level);

        var means = PredictMean(rows, offset);
        var critical = StudentTInference.GetCentralQuantile(new StudentTDistribution(DegreesOfFreedom), level);
        var result = new FittedInterval[means.Length];
        var factor = new double[Rank];
        for (var i = 0; i < means.Length; i++)
        {
            if (double.IsNaN(means[i]))
            {
                result[i] = new(double.NaN, double.NaN, double.NaN);
                continue;
            }

            ApplyFactor(rows.RowSpan(i), factor);
            var error = observation ? ResidualStandardDeviation : 0;
            foreach (var component in factor)
            {
                error = double.Hypot(error, component);
            }

            var (lower, upper) = StudentTInference.GetCentralInterval(means[i], error, critical);
            result[i] = new(means[i], lower, upper);
        }

        return result;
    }

    private FTestResult FTest(double statistic, int restrictions) => new(statistic, restrictions, DegreesOfFreedom,
        new FDistribution(restrictions, DegreesOfFreedom).UpperProbability(statistic));

    private void RequireFTest()
    {
        RequireInference();
        RequireResidualVariance();
    }

    private void RequireResidualVariance()
    {
        RequireDegreesOfFreedom();
        if (IsExact)
        {
            throw new InvalidOperationException("An F test requires positive residual variance.");
        }
    }

    /// <summary>Why a fit without residual degrees of freedom refuses every standard error, test and interval.</summary>
    internal const string NoDegreesOfFreedom = "Variance-based inference requires residual degrees of freedom.";

    private void RequireDegreesOfFreedom()
    {
        if (DegreesOfFreedom == 0)
        {
            throw new InvalidOperationException(NoDegreesOfFreedom);
        }
    }

    private protected override void RequireInference()
    {
        RequireDegreesOfFreedom();
        if (!(RoundingLimit.Factor <= LargestMovement) && !(Rounding.Factor <= LargestMovement))
        {
            throw new InvalidOperationException(RegressionRounding.DependentColumns);
        }

        RequireDigits();
    }

    /// <summary>Refuses a test that rounding could change.</summary>
    /// <param name="reduced">A nested fit, if the test compares it with this one.</param>
    private void RequireDigits(GaussianFit? reduced = null)
    {
        // The limit settles nearly every fit, and the movement itself needs the inverse of a matrix.
        if (!(Add(RoundingLimit, reduced?.RoundingLimit) <= LargestMovement) &&
            !(Add(Rounding, reduced?.Rounding) <= LargestMovement))
        {
            throw new InvalidOperationException(LostGaussianDigits);
        }

        double Add(RegressionRounding own, RegressionRounding? nested) =>
            nested is { } other ? own.Movement + reduced!.GetNestedMovement(other, Sigma) : own.Movement;
    }

    /// <summary>Gets how far rounding can move the fitted values of this model when a test compares it with a larger one.</summary>
    /// <param name="rounding">The rounding of this fit, or its limit.</param>
    /// <param name="unit">The residual standard deviation of the larger model.</param>
    internal double GetNestedMovement(RegressionRounding rounding, Scaled unit)
    {
        // If the model has only an intercept, its movement is the rounding of that. The residuals do not have this error if an
        // origin was subtracted first, and the comparison needs only them.
        return State.Slopes is null && KeepsOffsets ? 0 : rounding.Movement * Sigma.Ratio(unit);
    }

    /// <summary>Whether the residuals of this fit are no longer than the rounding error of the original data and of this fit.</summary>
    /// <param name="original">The specification before its means were subtracted from the responses.</param>
    /// <remarks>
    /// Decimal numbers on a straight line have such residuals, because each number is rounded once. An F test of these residuals has
    /// no meaning. Whole numbers near 4.5e15 can have real residuals of this length, but nothing tells them apart.
    /// </remarks>
    internal bool HasOnlyRounding(RegressionSpec original)
    {
        var length = GetLength(((GaussianResponse)original.Response).Values, Sigma);
        // If all offsets are equal, so is their rounding error, and that adds no noise.
        if (original.Offset is { } offset && offset.Values.IndexOfAnyExcept(offset.Values[0]) >= 0)
        {
            length += GetLength(offset.Values, Sigma);
        }

        // The data can also be exact. The residuals are then the rounding of this fit, and the 10 is a margin.
        var own = GetLength(((GaussianResponse)Specification.Response).Values, Sigma);
        return !(Math.Sqrt(DegreesOfFreedom) > UnitRoundoff * length + 10 * Rounding.Factor * own);
    }
}
