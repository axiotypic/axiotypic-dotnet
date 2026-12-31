// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The responses of a model with any link and variance law, and what each says about its linear predictor.</summary>
/// <remarks>
/// <para>
/// For a response y with the mean μ, the derivative dμ/dη and the variance V(μ), the score is <c>(y - μ) (dμ/dη) / V</c> and
/// the expected information is <c>(dμ/dη)² / V</c>. See equations 5 and 6 of
/// <see href="https://doi.org/10.1093/biomet/61.3.439">Wedderburn (1974)</see>. A binomial row has these for each trial.
/// </para>
/// Each expression below divides out what could overflow or cancel for its law.
/// </remarks>
internal sealed class GlmRows
{
    // The most by which a custom function can differ from what the others imply, as a part of its size.
    private const double Agreement = 1e-3;

    private static readonly CountRow s_impossible = new(0, 0, double.PositiveInfinity, 0);

    private readonly MeanLink _link;
    private readonly VarianceLaw _law;
    private readonly Response _response;
    private readonly bool _hasLikelihood;
    private readonly double[] _values;
    private readonly double _lowest;
    private readonly double _highest;

    internal GlmRows(GlmSpec spec, Response response)
    {
        _link = spec.Link;
        _law = spec.Variance;
        _response = response;
        _hasLikelihood = spec.Kind == GlmKind.Binomial;
        _values = GetValues(response);
        (_lowest, _highest) = _link.GetPredictorRange(_law.LowestMean, _law.HighestMean);
    }

    internal bool HasUnitDeviance => _law.HasUnitDeviance;

    /// <summary>Whether a step has the same meaning for any unit of the response. See <see cref="MeanLink.HasUnitFreePredictor"/>.</summary>
    internal bool HasUnitFreePredictor => _link.HasUnitFreePredictor;

    /// <summary>Gets the open interval of possible predictors, or the whole line for a custom link, whose range is unknown.</summary>
    internal (double Lowest, double Highest) PredictorRange => (_lowest, _highest);

    /// <summary>Gets the responses in the units of the mean, which are proportions for binomial data.</summary>
    /// <remarks>A missing response is NaN, and so is a proportion without trials.</remarks>
    internal static double[] GetValues(Response response)
    {
        var values = new double[response.Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = response switch
            {
                GaussianResponse gaussian => gaussian.Values[i],
                BinomialResponse binomial => (double)binomial.Successes[i] / binomial.Trials[i],
                PoissonResponse poisson => poisson.Missing[i] ? double.NaN : poisson.Counts[i],
            };
        }

        return values;
    }

    /// <summary>Gets the mean of a predictor, or NaN if the link or the variance law has none.</summary>
    internal static double GetMean(GlmSpec spec, double predictor)
    {
        var (lowest, highest) = spec.Link.GetPredictorRange(spec.Variance.LowestMean, spec.Variance.HighestMean);
        if (!(predictor > lowest && predictor < highest))
        {
            return double.NaN;
        }

        // A mean of a built-in link can round to a limit. That of a custom link can also lie beyond it.
        var mean = spec.Link.Evaluate(predictor).Mean;
        return mean >= spec.Variance.LowestMean && mean <= spec.Variance.HighestMean ? mean : double.NaN;
    }

    /// <summary>Gets a change of a possible predictor, no larger than the given one, that stays inside the range either way.</summary>
    internal double GetRoom(double predictor, double change) =>
        Math.Min(change, 1e-3 * Math.Min(predictor - _lowest, _highest - predictor));

    /// <summary>Gets the predictor of a mean from <see cref="GetStartingMeans"/>. A custom link can give any number.</summary>
    internal double GetPredictor(double mean) => _link.Transform(mean);

    /// <summary>Evaluates one row, without its weight. The deviance is infinite if the predictor has no possible mean.</summary>
    internal CountRow Evaluate(int row, double predictor)
    {
        if (!(predictor > _lowest && predictor < _highest))
        {
            return s_impossible;
        }

        var point = _link.Evaluate(predictor);
        if (_link.IsCustom && !(point.Mean > _law.LowestMean && point.Mean < _law.HighestMean && double.IsFinite(point.Derivative)))
        {
            return s_impossible;
        }

        if (_law.Kind == VarianceLaw.LawKind.Binomial)
        {
            return EvaluateBinomial(row, point);
        }

        var result = Evaluate(_values[row], point);
        return _response is BinomialResponse binomial ? result.Multiply(binomial.Trials[row]) : result;
    }

    // With s successes and f failures, the score is s p′/p - f p′/q.
    private CountRow EvaluateBinomial(int row, MeanPoint point)
    {
        var binomial = _response as BinomialResponse;
        double trials = binomial is null ? 1 : binomial.Trials[row];
        var successes = binomial is null ? _values[row] : binomial.Successes[row];
        var failures = trials - successes;
        var score = 0.0;
        var deviance = 0.0;
        var likelihood = 0.0;
        if (successes > 0)
        {
            score += successes * point.Rate;
            likelihood += successes * point.Log;
        }

        if (failures > 0)
        {
            score -= failures * point.ComplementRate;
            likelihood += failures * point.LogComplement;
        }

        deviance += CountRow.UnitDeviance(successes, trials, point.Mean, point.Log);
        deviance += CountRow.UnitDeviance(failures, trials, point.Complement, point.LogComplement);

        // One rate falls to zero faster than the other grows.
        var information = point.Rate == 0 || point.ComplementRate == 0 ? 0 : trials * point.Rate * point.ComplementRate;
        return Check(new(score, Math.Sqrt(information), 2 * deviance, _hasLikelihood ? likelihood : 0));
    }

    private CountRow Evaluate(double value, MeanPoint point)
    {
        var (mean, derivative) = point;
        var difference = value - mean;
        switch (_law.Kind)
        {
            case VarianceLaw.LawKind.Constant:
                return Check(new(difference * derivative, Math.Abs(derivative), difference * difference, 0));
            case VarianceLaw.LawKind.Poisson:
                return Check(new(difference * point.Rate, Math.Sqrt(mean) * Math.Abs(point.Rate),
                    2 * CountRow.UnitDeviance(value, 1, mean, point.Log), 0));
            case VarianceLaw.LawKind.Gamma:
                var relative = difference / mean;
                return Check(new(relative * point.Rate, Math.Abs(point.Rate),
                    2 * GammaFunctions.Deviance(relative, value / mean), 0));
            default:
                var variance = _law.Evaluate(mean);
                if (!(variance > 0) || !double.IsFinite(variance))
                {
                    return s_impossible;
                }

                // Rounding can make a deviance near zero negative.
                var deviance = _law.HasUnitDeviance ? Math.Max(_law.EvaluateUnitDeviance(value, mean), 0) : 0;
                return Check(new(difference * (derivative / variance), Math.Abs(derivative) / Math.Sqrt(variance), deviance, 0));
        }
    }

    private static CountRow Check(CountRow row) =>
        double.IsFinite(row.Score) && double.IsFinite(row.RootWeight) && double.IsFinite(row.Deviance) ? row : s_impossible;

    /// <summary>Gets the part of the log likelihood of one row that does not depend on the mean.</summary>
    internal double GetLogConstant(int row) => _hasLikelihood ? CountRow.LogConstant(_response, row) : 0;

    /// <summary>Whether the fit of a row gets better without end as its predictor falls, and as it rises.</summary>
    /// <remarks>This happens at a limit that the mean approaches but never reaches, such as a probability of zero.</remarks>
    internal (bool Falling, bool Rising) GetEndlessDirections(int row)
    {
        var (lowest, highest) = _link.MeanRange;
        return (_values[row] <= lowest, _values[row] >= highest);
    }

    /// <summary>Gets a mean near each response from which a fit can start.</summary>
    /// <param name="weights">The total weight of each row, without its trials.</param>
    /// <param name="blend">Whether to go halfway to the common mean.</param>
    internal double[] GetStartingMeans(ReadOnlySpan<double> weights, bool blend)
    {
        var binomial = _response as BinomialResponse;
        var (sum, total) = (0.0, 0.0);
        for (var i = 0; i < _values.Length; i++)
        {
            var weight = (weights.IsEmpty ? 1 : weights[i]) * (binomial is null ? 1 : binomial.Trials[i]);
            total += weight;
            sum += weight * (_values[i] - _values[0]);
        }

        var (linkLowest, linkHighest) = _link.MeanRange;
        var lowest = Math.Max(linkLowest, _law.LowestMean);
        var highest = Math.Min(linkHighest, _law.HighestMean);
        var center = _values[0] + sum / total;
        if (!(center > lowest && center < highest))
        {
            center = !double.IsFinite(lowest) ? highest - 1 : !double.IsFinite(highest) ? lowest + 1 : lowest + (highest - lowest) / 2;
        }

        var means = new double[_values.Length];
        for (var i = 0; i < means.Length; i++)
        {
            var value = binomial is not null && lowest >= 0 && highest <= 1
                ? (binomial.Successes[i] + 0.5) / (binomial.Trials[i] + 1.0) : _values[i];
            means[i] = !blend && value > lowest && value < highest ? value
                : 0.5 * Math.Clamp(value, lowest, highest) + 0.5 * center;
        }

        return means;
    }

    /// <summary>Checks that each response is possible, and that custom functions agree with each other at a few means.</summary>
    internal static void Validate(Response response, MeanLink link, VarianceLaw variance)
    {
        var values = GetValues(response);
        var (smallest, largest) = (double.PositiveInfinity, double.NegativeInfinity);
        for (var i = 0; i < values.Length; i++)
        {
            // Missing says which responses have no value. One without trials needs a frequency of zero.
            if (double.IsNaN(values[i]))
            {
                continue;
            }

            // The deviance of gamma data at zero is infinite.
            if (!(values[i] >= variance.LowestMean && values[i] <= variance.HighestMean)
                || (variance == VarianceLaw.Gamma && values[i] == 0))
            {
                throw new ArgumentException($"The {variance} variance law does not allow the response at row {i}.", nameof(response));
            }

            smallest = Math.Min(smallest, values[i]);
            largest = Math.Max(largest, values[i]);
        }

        if (smallest > largest || (!link.IsCustom && !variance.IsCustom))
        {
            return;
        }

        var center = smallest / 2 + largest / 2;
        var size = Math.Max(Math.Abs(smallest), Math.Abs(largest));
        ReadOnlySpan<double> candidates = [center, 0.75 * smallest + 0.25 * largest, 0.25 * smallest + 0.75 * largest];
        foreach (var candidate in candidates)
        {
            // Move a mean that is only possible as a limit into the range. Stay well inside for the differences.
            var (lowest, highest) = (Math.Max(variance.LowestMean, link.MeanRange.Lowest),
                Math.Min(variance.HighestMean, link.MeanRange.Highest));
            var mean = candidate > lowest && candidate < highest ? candidate
                : double.IsFinite(lowest) && double.IsFinite(highest) ? lowest + (highest - lowest) / 2
                : double.IsFinite(lowest) ? lowest + 1 : highest - 1;
            var room = Math.Min(Math.Min(mean - lowest, highest - mean), Math.Max(size, Math.Abs(mean)));
            var step = 1e-4 * (room > 0 ? room : 1);
            if (link.IsCustom)
            {
                CheckLink(link, mean, step);
            }

            if (variance.IsCustom)
            {
                CheckLaw(variance, values, mean, step);
            }
        }
    }

    private static void CheckLink(MeanLink link, double mean, double step)
    {
        var point = link.Evaluate(link.GetPredictor(mean));
        var slope = (link.GetPredictor(mean + step) - link.GetPredictor(mean - step)) / (2 * step);
        if (!(Math.Abs(point.Mean - mean) <= Agreement * step) || !(Math.Abs(point.Derivative * slope - 1) <= Agreement))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The functions of the {link} link do not agree with each other at the mean {mean}."), nameof(link));
        }
    }

    private static void CheckLaw(VarianceLaw variance, double[] values, double mean, double step)
    {
        var value = variance.GetVariance(mean);
        if (!variance.HasUnitDeviance)
        {
            return;
        }

        // The unit deviance is zero at the mean, and its derivative by the mean is -2 (y - μ) / V(μ).
        var agrees = Math.Abs(variance.EvaluateUnitDeviance(mean, mean)) <= step * step / value;
        for (var i = 0; i < values.Length && agrees; i++)
        {
            var response = values[i];
            if (double.IsNaN(response) || Math.Abs(response - mean) < 100 * step)
            {
                continue;
            }

            var expected = -2 * (response - mean) / value;
            var slope = (variance.EvaluateUnitDeviance(response, mean + step)
                - variance.EvaluateUnitDeviance(response, mean - step)) / (2 * step);
            agrees = Math.Abs(slope - expected) <= Agreement * Math.Abs(expected);
        }

        if (!agrees)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The unit deviance of the {variance} law does not agree with its variance at the mean {mean}."), nameof(variance));
        }
    }
}
