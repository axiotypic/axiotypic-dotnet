// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>Independent draws from a proposal, with weights that turn their average into one for the model.</summary>
/// <remarks>
/// Each weight is the density of the model at a draw over the density of the proposal. The average weight estimates the
/// integral of the model's density. It is the evidence only if the prior is proper and the density keeps every constant.
/// This class cannot check either. <see cref="CompiledModel.EstimateEvidence"/> can.
/// </remarks>
public sealed class WeightedDraws
{
    private readonly double[][] _positions;
    private readonly double[] _weights;

    private WeightedDraws(double[][] positions, double[] logWeights)
    {
        _positions = positions;
        var peak = logWeights.Max();
        if (!double.IsFinite(peak))
        {
            throw new InvalidOperationException("No draw has a finite weight above zero.");
        }

        double[] ratios = [.. logWeights.Select(value => Math.Exp(value - peak))];
        var sum = ratios.Sum();
        _weights = [.. ratios.Select(ratio => ratio / sum)];
        LogIntegral = peak + Math.Log(sum / ratios.Length);

        // Add up squared differences from an equal share. For almost equal weights, subtracting afterward would leave only
        // rounding, which can be negative.
        var spread = _weights.Sum(weight => Math.Pow(weight - (1.0 / Count), 2));
        EffectiveSize = Count / (1 + (Count * spread));
        RelativeError = Math.Sqrt(spread * Count / (Count - 1));
        LargestShare = _weights.Max();
    }

    public int Count => _weights.Length;

    /// <summary>Gets the log of the average weight.</summary>
    public double LogIntegral { get; }

    /// <summary>Gets the standard error of the average weight, as a share of that average.</summary>
    public double RelativeError { get; }

    /// <summary>Gets how many equal weights would be as spread out as these.</summary>
    public double EffectiveSize { get; }

    /// <summary>Gets the share of the total weight on one draw.</summary>
    public double LargestShare { get; }

    /// <summary>Gets whether many draws share the weight. A pass cannot show that the proposal reaches every region.</summary>
    /// <remarks>The limits are our own: at least 400 equal weights, and no more than 2% of the total on one draw.</remarks>
    public bool IsStable => EffectiveSize >= 400 && LargestShare <= 0.02;

    public static WeightedDraws Sample(CompiledModel model, SplitT proposal, int count, int seed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(proposal);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 2);
        var random = new Philox(seed);
        var positions = new double[count][];
        var logWeights = new double[count];
        var gradient = new double[model.CoordinateCount];
        for (var i = 0; i < count; i++)
        {
            positions[i] = new double[model.CoordinateCount];
            var proposed = proposal.Draw(random, positions[i]);
            logWeights[i] = LogDensity(model, positions[i], gradient) - proposed;
        }

        return new WeightedDraws(positions, logWeights);
    }

    // Far from the peak a part of the calculation can overflow and give NaN. The density is zero there.
    internal static double LogDensity(CompiledModel model, ReadOnlySpan<double> position, Span<double> gradient) =>
        model.Evaluate(position, gradient) is var value && double.IsNaN(value) ? double.NegativeInfinity : value;

    /// <summary>Averages a quantity over the model, and estimates the standard error of that average.</summary>
    public (double Mean, double StandardError) Average(Func<double[], double> quantity)
    {
        ArgumentNullException.ThrowIfNull(quantity);
        var values = Array.ConvertAll(_positions, position => quantity(position));
        var mean = values.Zip(_weights, (value, weight) => value * weight).Sum();
        return (mean, Math.Sqrt(values.Zip(_weights, (value, weight) => Math.Pow(weight * (value - mean), 2)).Sum()));
    }

    /// <summary>Finds how many draws reach a standard error, from the error of a smaller run.</summary>
    /// <remarks>
    /// The standard error falls with the square root of the number of draws. To halve it, take four times as many. A small
    /// target can need more draws than an <see cref="int"/> can count.
    /// </remarks>
    public static double DrawsNeeded(int pilotDraws, double pilotError, double targetError)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pilotDraws);
        ArgumentOutOfRangeException.ThrowIfNegative(pilotError);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetError);

        // Take off a trace of rounding first, so that a whole number stays the same.
        return Math.Max(0, Math.Ceiling((pilotDraws * Math.Pow(pilotError / targetError, 2)) - 1e-9));
    }

    /// <summary>Runs a pilot, chooses the size of the main run from it, and checks the main run.</summary>
    /// <exception cref="InvalidOperationException">
    /// A few draws hold most of the weight, or the target needs more draws than the limit.
    /// </exception>
    public static WeightedDraws ToPrecision(CompiledModel model, SplitT proposal, double relativeError, int seed,
        int pilotDraws = 2000, int maximumDraws = 200_000)
    {
        var pilot = Sample(model, proposal, pilotDraws, seed);
        Check(pilot);

        // The error of a pilot is itself an estimate, so take a tenth more than it asks for, and never fewer than the pilot.
        var count = Math.Max(pilotDraws, Math.Floor(1.1 * DrawsNeeded(pilotDraws, pilot.RelativeError, relativeError)));
        if (count > maximumDraws)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The main run for a relative error of {100 * relativeError:G3}% takes {count:G6} draws, and the limit is {maximumDraws}."));
        }

        var draws = Sample(model, proposal, (int)count, checked(seed + 1));
        Check(draws);
        return draws.RelativeError <= relativeError ? draws
            : throw new InvalidOperationException("The main run missed the target. Its error was larger than the pilot suggested.");

        static void Check(WeightedDraws draws)
        {
            if (!draws.IsStable)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The weights are unstable. {draws.Count} draws are worth {draws.EffectiveSize:F0} equal ones, and one holds {100 * draws.LargestShare:F0}% of the weight."));
            }
        }
    }
}
