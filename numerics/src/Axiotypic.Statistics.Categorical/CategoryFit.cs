// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A regular joint fit with one fixed total per nonempty profile.</summary>
public sealed class CategoryFit
{
    private readonly CategoryDesign _model;
    private readonly double[] _workingCoefficients;
    private readonly double[] _workingInformation;
    private readonly double[] _coefficients;
    private readonly double[] _score;
    private readonly double[] _information;
    private readonly double[] _covariance;
    private readonly CholeskyFactorization _factor;
    private readonly double[] _scales;

    internal CategoryFit(CategoryDesign model, double[] coefficients, double[] score, double[] information,
        CholeskyFactorization factor, double[] scales, int iterations, int df, double deviance, double logLikelihood)
    {
        _model = model;
        _workingCoefficients = coefficients;
        _workingInformation = information;
        _coefficients = model.Centered ? [.. coefficients] : coefficients;
        _score = score;
        _information = model.Centered ? [.. information] : information;
        _factor = factor;
        _scales = scales;
        Iterations = iterations;
        DegreesOfFreedom = df;
        Deviance = deviance;
        LogLikelihood = logLikelihood;
        var inverse = factor.GetInverse();
        _covariance = new double[Rank * Rank];
        for (var i = 0; i < Rank; i++)
            for (var j = 0; j <= i; j++)
                _covariance[i * Rank + j] = _covariance[j * Rank + i] = inverse[i, j] / scales[i] / scales[j];
        // Keep prediction and contrast solves in the same coordinates as the factor.
        if (model.Centered)
            model.Restore(_coefficients, _score, _information, _covariance);
    }

    /// <summary>Gets the training data, including empty profiles and the class order.</summary>
    public CategoricalResponseSpec Spec => _model.Spec;

    /// <summary>Gets the reference position for nominal logits, or null for ordered comparisons.</summary>
    public int? ReferenceClass => _model.Reference;

    /// <summary>Gets the cumulative constraints, or null for nominal and adjacent logits.</summary>
    public OrdinalConstraints? Constraints => _model.Constraints;

    /// <summary>Gets the number of free coefficients.</summary>
    public int Rank => _model.Rank;

    /// <summary>Gets the number of Newton steps. A step that had to be shortened after it was taken counts again.</summary>
    public int Iterations { get; }

    /// <summary>Gets the number of nonempty rows times (classes minus one), less the rank.</summary>
    public int DegreesOfFreedom { get; }

    /// <summary>Gets twice the loss of log likelihood from the saturated model.</summary>
    public double Deviance { get; }

    /// <summary>Gets the joint log likelihood with the multinomial coefficient for every profile.</summary>
    public double LogLikelihood { get; }

    /// <summary>Gets nominal coefficients by class then selected column, omitting the reference. Ordered models
    /// give cut or pair intercepts first, then slopes by column and, when separate, by cut.</summary>
    public ReadOnlySpan<double> Coefficients => _coefficients;

    /// <summary>Gets the cumulative cut intercepts, or an empty span for other models.</summary>
    public ReadOnlySpan<double> Thresholds => _model.Cumulative ? Coefficients[..(_model.Classes - 1)] : [];

    /// <summary>Gets the joint score at the solution, in coefficient order.</summary>
    public ReadOnlySpan<double> Score => _score;

    /// <summary>Gets the observed information in coefficient order.</summary>
    public ReadOnlyTensorSpan<double> Information => new(_information, [Rank, Rank]);

    /// <summary>Gets the inverse observed information in coefficient order.</summary>
    public ReadOnlyTensorSpan<double> Covariance => new(_covariance, [Rank, Rank]);

    /// <summary>Predicts probabilities in row order, with classes in axis order within each row.</summary>
    /// <remarks>Prediction includes rows with no trials. Their fitted counts are all zero.</remarks>
    /// <exception cref="ArgumentException">The rows are incomplete, outside the domain or use another schema.</exception>
    /// <exception cref="OverflowException">A logit is not finite, cumulative probabilities cross or the result is too large.</exception>
    public double[] Predict(DesignMatrix rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Predict(rows, []);
    }

    internal double[] Predict(DesignMatrix rows, ReadOnlySpan<double> shifts)
    {
        _model.CheckRows(rows);
        var result = new double[checked(rows.RowCount * _model.Classes)];
        var row = new CategoryRow(_model);
        for (var i = 0; i < rows.RowCount; i++)
        {
            Evaluate(row, rows, i);
            if (!shifts.IsEmpty)
            {
                // Subtract a common logit before adding small log prior weights.
                // An excluded class must not set the scale of the remaining ones.
                var largest = double.NegativeInfinity;
                for (var c = 0; c < shifts.Length; c++)
                    if (double.IsFinite(shifts[c]))
                        largest = Math.Max(largest, row.Eta[c]);
                for (var c = 0; c < shifts.Length; c++)
                    row.Eta[c] = double.IsFinite(shifts[c]) ? (row.Eta[c] - largest) + shifts[c] : double.NegativeInfinity;
                CategoryRow.LogSoftmax(row.Eta, row.LogMass);
            }
            for (var c = 0; c < _model.Classes; c++)
                result[i * _model.Classes + c] = Math.Exp(row.LogMass[c]);
        }
        return result;
    }

    internal double[] ProfileProbabilities(ReadOnlySpan<long> classTotals)
    {
        var result = new double[Spec.Response.Counts.Length];
        var row = new CategoryRow(_model);
        for (var i = 0; i < Spec.Response.Count; i++)
        {
            // A profile with no trials has zero mass even if its logit would overflow.
            var n = Spec.Response.Trials[i];
            if (n == 0)
                continue;
            Evaluate(row, Spec.Design, i);
            for (var c = 0; c < _model.Classes; c++)
                result[i * _model.Classes + c] = Math.Exp(row.LogMass[c]) * ((double)n / classTotals[c]);
        }
        return result;
    }

    /// <summary>Estimates log(P[numerator] / P[denominator]) at each row, with joint delta-method covariance.</summary>
    /// <exception cref="ArgumentException">A class index or prediction row is invalid, or the covariance exceeds the workspace.</exception>
    /// <exception cref="OverflowException">A logit, estimate or variance is outside the numerical range.</exception>
    public TableEstimate LogOdds(DesignMatrix rows, int numerator, int denominator) =>
        LogOdds(rows, numerator, denominator, []);

    internal TableEstimate LogOdds(DesignMatrix rows, int numerator, int denominator, ReadOnlySpan<long> totals)
    {
        ArgumentNullException.ThrowIfNull(rows);
        _model.CheckRows(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(numerator, _model.Classes);
        ArgumentOutOfRangeException.ThrowIfNegative(denominator);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(denominator, _model.Classes);
        var n = rows.RowCount;
        var width = totals.IsEmpty ? Rank : Rank + 1;
        if (n > 8192 || sizeof(double) * (long)n * (n + width + 3) > LogLinearOptions.DefaultMaxWorkspaceBytes)
            throw new ArgumentException("The joint contrast needs more than 256 MiB of dense workspace.", nameof(rows));
        if (!totals.IsEmpty && (numerator == denominator || Spec.Design.ColumnCount == 1))
            return new TableEstimate(n);

        var estimates = new double[n];
        var factors = new double[n * width];
        var gradient = new double[Rank];
        var row = new CategoryRow(_model);
        var shift = 0.0;
        double[] adjustment = [], sizes = [];
        if (!totals.IsEmpty)
        {
            var a = totals[numerator];
            var b = totals[denominator];
            shift = Math.Log((double)a / b);
            adjustment = new double[Rank];
            var shared = TotalGradient(row, numerator, denominator, a, b, adjustment);
            sizes = new double[n];
            Array.Fill(sizes, Math.Sqrt(1.0 / a + 1.0 / b));
            for (var i = 0; i < n; i++)
                factors[i * width + Rank] = shared;
        }
        for (var i = 0; i < n; i++)
        {
            Evaluate(row, rows, i);
            estimates[i] = row.Contrast(numerator, denominator, gradient) - shift;
            if (!totals.IsEmpty)
                PinnedPrimitives.Subtract(gradient, adjustment, gradient);
            for (var j = 0; j < Rank; j++)
                gradient[j] /= _scales[j];
            _factor.SolveLower(gradient, factors.AsSpan(i * width, Rank));
        }
        return new TableEstimate(estimates, factors, sizes);
    }

    // Differentiate the fitted log class-total ratio before forming the covariance.
    // Its coefficient gradient is the information times the two reciprocal totals
    // in intercept coordinates. The independent Poisson profile totals contribute
    // the same extra direction to every prediction, with variance sum(n * mean^2).
    private double TotalGradient(CategoryRow row, int numerator, int denominator, long a, long b, Span<double> gradient)
    {
        // Retrospective fits use the full design in each class, with class zero as reference.
        var weights = new double[_model.Classes];
        weights[numerator] = 1.0 / a;
        weights[denominator] = -1.0 / b;
        for (var c = 1; c < weights.Length; c++)
        {
            var intercept = (c - 1) * Spec.Design.ColumnCount;
            var weight = weights[c] - weights[0];
            if (weight != 0)
                PinnedPrimitives.MultiplyAdd(_workingInformation.AsSpan(intercept * Rank, Rank), weight, gradient, gradient);
        }

        var variance = 0.0;
        for (var i = 0; i < Spec.Response.Count; i++)
        {
            var n = Spec.Response.Trials[i];
            if (n == 0)
                continue;
            Evaluate(row, Spec.Design, i);
            var mean = Math.Exp(row.LogMass[numerator]) / a - Math.Exp(row.LogMass[denominator]) / b;
            variance += n * mean * mean;
        }
        return Math.Sqrt(variance);
    }

    private void Evaluate(CategoryRow row, DesignMatrix rows, int i)
    {
        if (!row.Evaluate(rows.RowSpan(i), _workingCoefficients))
            throw new OverflowException($"Invalid or unordered logits in row {i}.");
    }
}
