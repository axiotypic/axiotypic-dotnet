// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

// Damped Newton iteration on half the deviance in centered predictor coordinates.
internal sealed class CategorySolver(CategoryDesign model, CancellationToken token)
{
    private const int Limit = 100;
    private const double Tolerance = 1e-10;
    private readonly CategoryRow _row = new(model);
    private readonly double[] _score = new double[model.Rank];
    private readonly double[] _information = new double[model.Rank * model.Rank];

    internal static FitResult<CategoryFit> Fit(CategoryDesign model, CancellationToken token)
    {
        if (model.Spec.Design.Missing.Count != 0)
            return new MissingData(model.Spec.Design.Missing);
        var totals = new long[model.Classes];
        var response = model.Spec.Response;
        var active = 0;
        var saturated = 0.0;
        for (var i = 0; i < response.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var n = response.Trials[i];
            if (n == 0)
                continue;
            active++;
            // Conditioning independent Poisson counts on their sum gives the full
            // multinomial constant without cancellation of large log factorials.
            saturated -= new PoissonDistribution(n).LogProbability(n);
            for (var c = 0; c < totals.Length; c++)
            {
                var y = response.Counts[i * totals.Length + c];
                totals[c] += y;
                if (y > 0)
                    saturated += new PoissonDistribution(y).LogProbability(y);
            }
        }
        if (active == 0)
            return new RankDeficient();
        if (totals.Contains(0L) && model.AbsenceSeparates(totals))
            return new Separated(0);
        var df = active * (model.Classes - 1) - model.Rank;
        if (df < 0)
            return new RankDeficient();

        model.Center(token);
        var start = new double[model.Rank];
        if (model.Cumulative)
        {
            long below = 0, above = totals.Sum();
            for (var c = 0; c < totals.Length - 1; c++)
            {
                below += totals[c];
                above -= totals[c];
                start[c] = Math.Log((double)below / above);
            }
        }
        var result = new CategorySolver(model, token).Solve(start, df, saturated);
        // The solver tests only the directions of its own steps. When some rows are not separated, each step keeps a
        // small change in them that rules it out. Search for any other direction before giving up.
        return result.Value is NotConverged stopped && SeparationSearch.Find(model, token) == true
            ? new Separated(stopped.Iterations)
            : result;
    }

    private FitResult<CategoryFit> Solve(double[] beta, int df, double saturated)
    {
        var p = beta.Length;
        var trial = new double[p];
        var scales = new double[p];
        var normalized = new double[p * p];
        var step = new double[p];
        double[] delta = [];
        double scale = 0, shortest = 0;
        for (var iteration = 0; iteration < Limit; iteration++)
        {
            var loss = Evaluate(beta, derivatives: true);
            if (!double.IsFinite(loss))
                return new NotConverged(iteration);

            var regular = true;
            for (var i = 0; i < p; i++)
            {
                scales[i] = Math.Sqrt(_information[i * p + i]);
                regular &= scales[i] > 0 && double.IsFinite(scales[i]);
                step[i] = _score[i] / scales[i];
                for (var j = 0; j <= i; j++)
                {
                    var entry = _information[i * p + j];
                    _information[j * p + i] = entry;
                    normalized[i * p + j] = normalized[j * p + i] = entry / scales[i] / scales[j];
                }
            }
            CholeskyFactorization? factor = null;
            if (!regular || !CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(normalized, [p, p]), out factor)
                || factor.EstimateReciprocalConditionNumber() < 1e-14)
            {
                if (iteration == 0)
                    return new RankDeficient();
                // The last step can go so far that the fitted probabilities round to zero or one and lose the curvature.
                // Shorten it. The loss is convex, so a part of an accepted step is also acceptable.
                scale *= 0.25;
                if (scale < shortest)
                    return new NotConverged(iteration);
                for (var i = 0; i < p; i++)
                    beta[i] = trial[i] + scale * delta[i];
                continue;
            }

            delta = factor.Solve(step);
            for (var i = 0; i < p; i++)
                delta[i] /= scales[i];

            // A diminishing score alone also occurs when the MLE is infinite.
            var change = LargestChange(delta, out var separated);
            if (!double.IsFinite(change))
                return new NotConverged(iteration);
            if (separated)
                return new Separated(iteration);
            if (change <= Tolerance && GapsConverged(beta, delta))
            {
                token.ThrowIfCancellationRequested();
                var fit = new CategoryFit(model, beta, _score, _information, factor, scales, iteration,
                    df, 2 * loss, saturated - loss);
                for (var j = 0; j < p; j++)
                    if (!(fit.Covariance[j, j] > 0 && double.IsFinite(fit.Covariance[j, j]))
                        || !double.IsFinite(fit.Information[j, j]) || !double.IsFinite(fit.Coefficients[j])
                        || !double.IsFinite(fit.Score[j]))
                        return new NotConverged(iteration);
                return fit;
            }

            var decrease = PinnedPrimitives.Dot(_score, delta);
            var accepted = false;
            // Where the curvature almost vanishes, a step can change a logit by far more than 10¹². Limit how small
            // that change can get, not only the part of the step.
            shortest = 1e-12 / Math.Max(1, change);
            for (scale = 1.0; scale >= shortest; scale *= 0.5)
            {
                for (var i = 0; i < p; i++)
                    trial[i] = beta[i] + scale * delta[i];
                var next = Evaluate(trial, derivatives: false);
                if (next <= loss - 0.0001 * scale * decrease + 1e-13 * Math.Max(1, loss))
                {
                    (beta, trial) = (trial, beta);
                    accepted = true;
                    break;
                }
            }
            if (!accepted)
                return new NotConverged(iteration + 1);
        }
        return new NotConverged(Limit);
    }

    // With shared slopes, the cut gaps are the same for all profiles.
    // Only separate slopes can make an empty profile constrain the fit.
    private bool NeedsEvaluation(int trials) => trials > 0 || model.Constraints?.Domain != null;

    // A small step on the observed rows can still take a cut gap to zero at
    // another point of the domain. Such a boundary has no regular covariance.
    private bool GapsConverged(double[] beta, double[] delta)
    {
        if (!model.Cumulative)
            return true;
        for (var i = 0; i < model.Spec.Design.RowCount; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!NeedsEvaluation(model.Spec.Response.Trials[i]))
                continue;
            var counts = model.Spec.Response.Counts.Slice(i * model.Classes, model.Classes);
            if (!_row.GapsConverged(model.Spec.Design.RowSpan(i), beta, delta, counts, Tolerance))
                return false;
        }
        if (model.Constraints?.Domain is not { } domain)
            return true;
        for (var i = 0; i < domain.RowCount; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!_row.GapsConverged(domain.RowSpan(i), beta, delta, [], Tolerance))
                return false;
        }
        return true;
    }

    private double Evaluate(double[] beta, bool derivatives)
    {
        if (derivatives)
        {
            Array.Clear(_score);
            Array.Clear(_information);
        }
        if (model.Constraints?.Domain is { } domain)
            for (var i = 0; i < domain.RowCount; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!_row.Evaluate(domain.RowSpan(i), beta))
                    return double.PositiveInfinity;
            }

        var response = model.Spec.Response;
        var loss = 0.0;
        for (var i = 0; i < response.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var n = response.Trials[i];
            if (!NeedsEvaluation(n))
                continue;
            if (!_row.Evaluate(model.Spec.Design.RowSpan(i), beta))
                return double.PositiveInfinity;
            if (n == 0)
                continue;
            var counts = response.Counts.Slice(i * model.Classes, model.Classes);
            for (var c = 0; c < model.Classes; c++)
            {
                var y = counts[c];
                var logP = _row.LogMass[c];
                var mean = n * Math.Exp(logP);
                if (y == 0)
                    loss += mean;
                else
                {
                    // Include the linear term per cell. It sums to zero in a profile
                    // and gives accurate deviances arbitrarily close to saturation.
                    // Subtracting a rounded logarithm would leave an error in proportion to
                    // the count, which can hide the last gains when counts are large.
                    var d = (mean - y) / y;
                    loss += Math.Abs(d) <= 0.5
                        ? y * GammaFunctions.Deviance(d, mean / y)
                        : mean - y + y * (Math.Log((double)y / n) - logP);
                }
            }
            if (derivatives)
                _row.AddDerivatives(counts, n, _score, _information);
        }
        return loss;
    }

    private double LargestChange(double[] delta, out bool separated)
    {
        var response = model.Spec.Response;
        var largest = 0.0;
        var opposed = false;
        var gain = 0.0;
        for (var i = 0; i < response.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (response.Trials[i] == 0)
                continue;
            // Only the linear predictors are needed. A step in cut coordinates need
            // not itself have ordered entries.
            _row.LinearPredictors(model.Spec.Design.RowSpan(i), delta);
            var eta = _row.Eta;
            var best = TensorPrimitives.IndexOfMax(eta);
            var max = eta[best];
            largest = Math.Max(largest, Math.Max(max, -TensorPrimitives.Min(eta)));
            for (var c = 0; c < model.Classes; c++)
            {
                if (response.Counts[i * model.Classes + c] == 0)
                    continue;
                if (model.Cumulative)
                {
                    var up = eta[c];
                    var down = c == 0 ? 0 : -eta[c - 1];
                    gain = Math.Max(gain, Math.Max(up, down));
                    opposed |= (up < 0 && -up > _row.DirectionError(c, delta))
                        || (down < 0 && -down > _row.DirectionError(c - 1, delta));
                }
                else
                {
                    if (eta[c] < max)
                        opposed |= max - eta[c] > _row.DirectionError(best, delta) + _row.DirectionError(c, delta);
                    gain = largest;
                }
            }
        }
        separated = gain > 1e-8 && !opposed && model.Constraints?.Domain == null;
        return largest;
    }
}
