// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>Averages over the two chances at 55 and 75 °F with sums on a grid, and no random numbers.</summary>
/// <remarks>
/// The grid has equal steps in the log odds of each chance, from −70 to 70. The function there is smooth and falls to zero
/// on both sides. For such a function the error of a plain sum falls exponentially as the step gets smaller. For these
/// flights the relative error is below 1e-8 with a step of 0.5, and below 1e-12 with 0.25. The tests compare the sums with
/// another program. A grid is practical for two parameters, and not for many more.
/// </remarks>
public sealed class FlightIntegral
{
    private const double Limit = 70;

    // Two log chances this close are equal, apart from the rounding of the sums.
    private const double Tie = 1e-9;

    private readonly Flight[] _flights;
    private readonly int[] _temperatureOf;

    // One entry per point: the log prior weight, and the slope of the line.
    private readonly double[] _prior;
    private readonly double[] _slope;

    // For each temperature, the log chance of no trouble and of trouble at every point.
    private readonly (double[] No, double[] Yes)[] _terms;

    private FlightIntegral(Flight[] flights, int[] temperatureOf, double[] prior, double[] slope, (double[], double[])[] terms)
    {
        (_flights, _temperatureOf, _prior, _slope, _terms) = (flights, temperatureOf, prior, slope, terms);
        All = Average(omitted: null);
    }

    /// <summary>Gets the averages over the posterior of every flight.</summary>
    public FlightPosterior All { get; }

    /// <summary>Prepares the grid for one link. The prior is <see cref="LaunchModel.Chances"/>.</summary>
    public static FlightIntegral Create(LinkCurve link, IReadOnlyList<Flight> flights, double step = 0.5)
    {
        ArgumentNullException.ThrowIfNull(link);
        var (low, high) = (LaunchModel.Chances.Probabilities[0], LaunchModel.Chances.Probabilities[1]);
        var temperatures = flights.Select(flight => flight.Temperature).Distinct().ToArray();
        var count = (int)Math.Round(2 * Limit / step) + 1;
        double[] logOdds = [.. Enumerable.Range(0, count).Select(i => (i * step) - Limit)];
        double[] heights = [.. logOdds.Select(z => Height(link, z))];
        double[] lowWeights = [.. logOdds.Select(z => LogWeight(low, z, step))];
        double[] highWeights = [.. logOdds.Select(z => LogWeight(high, z, step))];

        var prior = new List<double>();
        var slope = new List<double>();
        var lines = new List<(double Low, double High)>();
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                // A likelihood is at most one, so a point with this little prior weight cannot matter.
                if (lowWeights[i] + highWeights[j] is > -48 and var weight)
                {
                    prior.Add(weight);
                    slope.Add((heights[j] - heights[i]) / 20);
                    lines.Add((heights[i], heights[j]));
                }
            }
        }

        var terms = Array.ConvertAll(temperatures, temperature =>
        {
            var (no, yes) = (new double[lines.Count], new double[lines.Count]);
            var share = (temperature - 55) / 20.0;
            for (var k = 0; k < no.Length; k++)
            {
                (no[k], yes[k]) = LogChances(link, lines[k].Low + (share * (lines[k].High - lines[k].Low)));
            }

            return (no, yes);
        });
        return new FlightIntegral([.. flights], [.. flights.Select(flight => Array.IndexOf(temperatures, flight.Temperature))],
            [.. prior], [.. slope], terms);
    }

    /// <summary>Averages over the posterior of the other flights. The prior stays the same.</summary>
    public FlightPosterior Without(int omitted) => Average(omitted);

    /// <summary>Gets the log chance of exactly these results for the flights, before seeing any.</summary>
    /// <remarks>
    /// Different results can have the same chance. With the logit link it depends only on the number of flights with trouble
    /// and on the sum of their temperatures. A comparison with the real results must count such a tie, so this gives exactly
    /// the chance of the real results to any others within 1e-9 of it.
    /// </remarks>
    /// <param name="trouble">One 0 or 1 for each flight.</param>
    public double LogEvidence(ReadOnlySpan<double> trouble)
    {
        var counts = new (double No, double Yes)[_terms.Length];
        for (var i = 0; i < _flights.Length; i++)
        {
            ref var count = ref counts[_temperatureOf[i]];
            count = (count.No + 1 - trouble[i], count.Yes + trouble[i]);
        }

        var logChance = Weights(counts).LogSum;
        return Math.Abs(logChance - All.LogEvidence) <= Tie ? All.LogEvidence : logChance;
    }

    private FlightPosterior Average(int? omitted)
    {
        var counts = new (double No, double Yes)[_terms.Length];
        for (var i = 0; i < _flights.Length; i++)
        {
            if (i != omitted)
            {
                ref var count = ref counts[_temperatureOf[i]];
                count = (count.No + 1 - _flights[i].Trouble, count.Yes + _flights[i].Trouble);
            }
        }

        var (weights, logEvidence) = Weights(counts);
        double[] chances = [.. _terms.Select(term => Mean(weights, term.Yes, Math.Exp))];
        double[][] logs = [.. _terms.Select(term => new[] { Mean(weights, term.No, x => x), Mean(weights, term.Yes, x => x) })];
        return new FlightPosterior(logEvidence, Mean(weights, _slope, x => x), [.. _temperatureOf.Select(k => chances[k])],
            [.. _flights.Select((flight, i) => logs[_temperatureOf[i]][flight.Trouble])]);
    }

    private (double[] Weights, double LogSum) Weights((double No, double Yes)[] counts)
    {
        var logs = (double[])_prior.Clone();
        for (var k = 0; k < counts.Length; k++)
        {
            var ((no, yes), (logNo, logYes)) = (counts[k], _terms[k]);
            for (var i = 0; i < logs.Length; i++)
            {
                logs[i] += (no * logNo[i]) + (yes * logYes[i]);
            }
        }

        var peak = logs.Max();
        var weights = Array.ConvertAll(logs, value => Math.Exp(value - peak));
        var sum = weights.Sum();
        return (Array.ConvertAll(weights, weight => weight / sum), peak + Math.Log(sum));
    }

    private static double Mean(double[] weights, double[] values, Func<double, double> convert)
    {
        var sum = 0.0;
        for (var i = 0; i < weights.Length; i++)
        {
            sum += weights[i] * convert(values[i]);
        }

        return sum;
    }

    // The log of a step times the density of the log odds, which is p^a (1 - p)^b / B(a, b).
    private static double LogWeight(BetaDistribution chance, double logOdds, double step)
    {
        var (a, b) = (chance.Alpha, chance.Beta);
        return Math.Log(step) - (a * SoftPlus(-logOdds)) - (b * SoftPlus(logOdds)) + chance.LogDensity(0.5)
            - ((a + b - 2) * Math.Log(0.5));
    }

    // Finds the height of the line from the log odds, which describe a chance near one as well as a chance near zero.
    private static double Height(LinkCurve link, double logOdds) => link.Name switch
    {
        "probit" => -Math.Sign(logOdds) * NormalDistribution.Standard.Quantile(1 / (1 + Math.Exp(Math.Abs(logOdds)))),
        "cloglog" => Math.Log(SoftPlus(logOdds)),
        _ => logOdds,
    };

    private static (double No, double Yes) LogChances(LinkCurve link, double height)
    {
        if (link.Name == "cloglog")
        {
            // 1 - exp(-r) is 2 sinh(r / 2) exp(-r / 2), which keeps its digits when r is small.
            var rate = Math.Exp(height);
            return (-rate, rate < 1 ? Math.Log(2 * Math.Sinh(rate / 2)) - (rate / 2) : Math.Log(1 - Math.Exp(-rate)));
        }

        return link.Name == "probit" ? (LogNormal(-height), LogNormal(height)) : (-SoftPlus(height), -SoftPlus(-height));
    }

    // Far below zero the normal probability is too small for a double, so use its asymptotic series there.
    private static double LogNormal(double x) => x > -30
        ? Math.Log(NormalDistribution.Standard.CumulativeProbability(x))
        : (-0.5 * x * x) - Math.Log(-x * Math.Sqrt(2 * Math.PI)) + Math.Log(1 - (1 / (x * x)) + (3 / (x * x * x * x)));

    // Gets ln(1 + exp(x)). With y = exp(-|x|), ln(1 + y) is 2 atanh(y / (2 + y)), which keeps its digits when y is small.
    private static double SoftPlus(double x)
    {
        var y = Math.Exp(-Math.Abs(x));
        return Math.Max(x, 0) + (2 * Math.Atanh(y / (2 + y)));
    }
}
