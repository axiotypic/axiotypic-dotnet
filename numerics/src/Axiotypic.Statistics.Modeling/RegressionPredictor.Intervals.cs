// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Modeling;

public sealed partial class RegressionPredictor
{
    /// <summary>Predicts the mean of each row with two limits that show how uncertain it is.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="PredictedIntervals.Kind"/> of the result says what the level means, which depends on the fit:
    /// </para>
    /// <list type="bullet">
    /// <item><description>A posterior gives a credible interval. The limits are quantiles of the means in the draws. At a level of
    /// 0.9 they estimate the 5% and 95% quantiles. If the draws have weights, a limit is the first mean at which the sum of the
    /// weights reaches the probability, even if all weights are equal. Otherwise it is interpolated between two
    /// draws.</description></item>
    /// <item><description>A Gaussian fit gives a confidence interval from the t distribution. It has the same bits as
    /// <c>GetConfidenceIntervals</c> on the fit.</description></item>
    /// <item><description>A logistic or Poisson fit gives a confidence interval from the normal distribution. The limits are
    /// calculated for the linear predictor and then turned into means, so a probability stays between 0 and 1. They also have the
    /// same bits as those of the fit.</description></item>
    /// <item><description>A mixed fit has no intervals. The covariance of its coefficients leaves out how uncertain the group
    /// effects are, so the limits would be too close together.</description></item>
    /// </list>
    /// <para>
    /// A single new observation varies more than its mean, so these limits are too narrow for one. Each interval is for one row
    /// alone. An offset, an exposure and a number of trials are known numbers and add no uncertainty.
    /// </para>
    /// For a posterior, one buffer holds the draws of one row at a time. The call never stores every draw of every row.
    /// </remarks>
    /// <param name="data">The frame.</param>
    /// <param name="level">The level of the intervals, between 0 and 1, such as 0.9. There is no default, because the fits and the
    /// posteriors of Axiotypic have different ones.</param>
    /// <param name="options">The scale, or null for <see cref="DefaultScale"/>.</param>
    /// <returns>The means, which are those of <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/>, and their limits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not between 0 and 1.</exception>
    /// <exception cref="InvalidOperationException">The predictor comes from a mixed fit, or from a fit without residual degrees of
    /// freedom. Or it has no covariance, because <see cref="PredictorOptions.IncludeCovariance"/> was false. Or rounding could
    /// change the limits of a Gaussian fit.</exception>
    /// <exception cref="ArgumentException">The model does not have the scale, or
    /// <see cref="Predict(IReadOnlyDataFrame, PredictionScale)"/> would refuse the frame.</exception>
    /// <exception cref="OverflowException">A row with complete inputs has a prediction outside the range of a double. For a
    /// Gaussian fit, its standard error can be outside the range too.</exception>
    /// <example>
    /// Load a predictor and get 90% intervals for the rows of a frame.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    ///
    /// static void Print(RegressionPredictor predictor, IReadOnlyDataFrame rows)
    /// {
    ///     var intervals = predictor.PredictIntervals(rows, level: 0.9);
    ///     for (var i = 0; i &lt; intervals.RowCount; i++)
    ///     {
    ///         Console.WriteLine($"{intervals.Means[i]:F2}, {intervals.Kind} from {intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}");
    ///     }
    /// }
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let print (predictor: RegressionPredictor) (rows: IReadOnlyDataFrame) =
    ///     let intervals = predictor.PredictIntervals(rows, level = 0.9)
    ///
    ///     for i in 0 .. intervals.RowCount - 1 do
    ///         printfn $"{intervals.Means[i]:F2}, {intervals.Kind} from {intervals.Lower[i]:F2} to {intervals.Upper[i]:F2}"
    /// </code>
    /// </example>
    public PredictedIntervals PredictIntervals(IReadOnlyDataFrame data, double level, PredictionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        StudentTInference.ValidateLevel(level);
        var scale = options?.Scale ?? DefaultScale;
        CheckScale(scale, nameof(options));
        CheckIntervals();
        var frame = new PredictorFrame(_state, new FrameColumnIndex(data, nameof(data)), scale);
        var intervals = new PredictedIntervals(frame.RowCount, level, scale,
            _state.Posterior is null ? IntervalKind.Confidence : IntervalKind.Credible);
        if (_state.Posterior is { } posterior)
        {
            WriteIntervals(posterior, frame, intervals);
        }
        else
        {
            WriteIntervals(_state.Covariance!, frame, intervals);
        }

        return intervals;
    }

    /// <summary>Checks that the predictor has what intervals need.</summary>
    private void CheckIntervals()
    {
        if (_state.Posterior is not null)
        {
            return;
        }

        if (_state.Effects.Count > 0)
        {
            throw new InvalidOperationException("A mixed fit has no intervals. The covariance of its coefficients leaves out the " +
                "uncertainty of the group effects, so the limits would be too close together. Use Predict for the means, or fit a " +
                "Bayesian model, whose draws include that uncertainty.");
        }

        if (_state.Covariance is null)
        {
            throw new InvalidOperationException(Link == Link.Identity && _state.ResidualScale is null
                ? "The fit had no residual degrees of freedom, so it cannot estimate how uncertain a mean is. Fit it to more rows " +
                    "or with fewer columns."
                : "This predictor has no covariance, which intervals need. Create it from the full fit again, and leave " +
                    $"{nameof(PredictorOptions)}.{nameof(PredictorOptions.IncludeCovariance)} at true.");
        }

        _errors?.RequireDigits();
    }

    private void WriteIntervals(PredictorPosterior posterior, PredictorFrame frame, PredictedIntervals intervals)
    {
        var tail = (1 - intervals.Level) / 2;
        var draws = new double[posterior.DrawCount];
        var weights = posterior.Weights is null ? null : new double[draws.Length];
        Span<double> limits = stackalloc double[2];
        for (var i = 0; i < intervals.RowCount; i++)
        {
            if (!PredictRow(posterior, frame, i, intervals.Scale, draws))
            {
                intervals.Set(i, double.NaN, double.NaN, double.NaN);
                continue;
            }

            var mean = posterior.Average(draws, intervals.Scale);
            CheckPrediction(!double.IsInfinity(mean), i);

            // These are the rules of VariableDraws in the Bayesian package.
            if (weights is null)
            {
                Stats.Quantiles<double>(draws, [tail, 1 - tail], limits);
            }
            else
            {
                // The sort keeps each weight with its draw, so each row needs the weights in their own order again.
                posterior.Weights!.Value.Span.CopyTo(weights);
                Array.Sort(draws, weights);
                (limits[0], limits[1]) = WeightedQuantiles.Find(draws, weights, tail, 1 - tail);
            }

            intervals.Set(i, mean, limits[0], limits[1]);
        }
    }

    private void WriteIntervals(PredictorCovariance covariance, PredictorFrame frame, PredictedIntervals intervals)
    {
        var row = frame.Row;
        var critical = _errors is null ? CountErrors.GetCritical(intervals.Level)
            : StudentTInference.GetCentralQuantile(new StudentTDistribution(covariance.DegreesOfFreedom), intervals.Level);
        var factor = new double[row.Population.Length];
        for (var i = 0; i < intervals.RowCount; i++)
        {
            if (frame.Read(i))
            {
                intervals.Set(i, double.NaN, double.NaN, double.NaN);
                continue;
            }

            var predictor = Evaluate(row.Population, row.Offset);
            CheckPredictor(double.IsFinite(predictor), i);
            var mean = Restore(predictor, intervals.Scale, frame.Trials, i);
            CheckPrediction(!double.IsInfinity(mean), i);
            if (_errors is not null)
            {
                _errors.ApplyFactor(row.Population, factor);
                var (low, high) = StudentTInference.GetCentralInterval(mean, CountErrors.GetLength(factor), critical);
                intervals.Set(i, mean, low, high);
                continue;
            }

            var (lower, upper) = CountErrors.GetLimits(covariance.Factor!.Value.Span, row.Population, predictor, critical, factor);
            // Rounding in the inverse link must not move a limit past the mean.
            intervals.Set(i, mean, Math.Min(Restore(lower, intervals.Scale, frame.Trials, i), mean),
                Math.Max(Restore(upper, intervals.Scale, frame.Trials, i), mean));
        }
    }
}
