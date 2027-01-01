// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The estimated chance of going past each time without an event, such as a relapse, when some people were last seen
/// before they had one.
/// </summary>
/// <remarks>
/// <para>
/// The curve is a step function. It is one before the first event, falls at each of <see cref="Times"/> to the
/// probability at the same position in <see cref="Probabilities"/>, and stays there until the next.
/// </para>
/// <para>
/// The estimate assumes that people who leave early have the same prospects as those who stay. If people leave because
/// they feel worse, the curve is too high.
/// </para>
/// <para>
/// The times are in double precision. Large integers or decimals with many digits are rounded first, so times that are
/// very close for their size can become one. An instance is immutable and keeps no reference to the input.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics;
///
/// // Events at 1, 3 and 5. Two people left at 2 and 4 without one.
/// int[] times = [1, 2, 3, 4, 5];
/// bool[] hadEvent = [true, false, true, false, true];
/// var curve = SurvivalCurve.KaplanMeier(times, hadEvent);
/// double past = curve.SurvivalProbability(3); // 8/15
/// double error = curve.StandardErrors[1];     // 0.248
/// double median = curve.Median;               // 5
/// </code>
/// </example>
public sealed class SurvivalCurve
{
    private readonly double[] _times;
    private readonly int[] _atRisk;
    private readonly int[] _events;
    private readonly double[] _probabilities;
    private readonly double[] _standardErrors;

    private SurvivalCurve(ReadOnlySpan<double> sorted, ReadOnlySpan<bool> hadEvent)
    {
        Count = sorted.Length;
        LastTime = sorted[^1];

        var steps = CountEventTimes(sorted, hadEvent);
        _times = new double[steps];
        _atRisk = new int[steps];
        _events = new int[steps];
        _probabilities = new double[steps];
        _standardErrors = new double[steps];

        // Until someone leaves early, the curve is its height at the start of the run times the share of the run still
        // left. So rounding adds up only over the runs, and with no early leavers the curve is the share of the sample.
        var (runHeight, runSize, runs) = (1.0, Count, 1);
        var (probability, left, greenwood) = (1.0, Count, 0.0);
        var step = 0;
        var start = 0;
        while (start < sorted.Length)
        {
            var end = EndOfTie(sorted, start);
            var events = hadEvent[start..end].Count(true);
            if (events > 0)
            {
                // Everyone not yet passed is at risk, including those who leave at this very time.
                var atRisk = sorted.Length - start;
                if (atRisk != left)
                {
                    (runHeight, runSize) = (probability, atRisk);
                    runs++;
                }

                left = atRisk - events;
                probability = runHeight * ((double)left / runSize);
                greenwood += events / ((double)atRisk * left);

                _times[step] = sorted[start];
                _atRisk[step] = atRisk;
                _events[step] = events;
                _probabilities[step] = probability;
                _standardErrors[step] = left == 0 ? double.NaN : probability * Math.Sqrt(greenwood);
                step++;
            }

            start = end;
        }

        Median = FindMedian(runs);
    }

    /// <summary>Gets the number of people.</summary>
    public int Count { get; }

    /// <summary>Gets the largest time of anyone, with or without an event. The data say nothing about later times.</summary>
    public double LastTime { get; }

    /// <summary>Gets the different times at which events happened, in ascending order. It is empty if there were none.</summary>
    public ReadOnlySpan<double> Times => _times;

    /// <summary>
    /// Gets how many people were still at risk just before each of <see cref="Times"/>. Someone who leaves at that time
    /// still counts.
    /// </summary>
    public ReadOnlySpan<int> AtRisk => _atRisk;

    /// <summary>Gets the number of events at each of <see cref="Times"/>.</summary>
    public ReadOnlySpan<int> Events => _events;

    /// <summary>Gets the estimated chance of going past each of <see cref="Times"/> without an event.</summary>
    public ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>
    /// Gets Greenwood's standard error of each of <see cref="Probabilities"/>. It is NaN where the curve has reached zero,
    /// because nobody is left and the formula divides by zero.
    /// </summary>
    /// <remarks>
    /// The error is the probability S times the square root of the sum of d / (n (n − d)), over the event times so far
    /// with n people at risk and d events. It is an approximation for large samples. It can be too small if few
    /// people are still at risk.
    /// </remarks>
    public ReadOnlySpan<double> StandardErrors => _standardErrors;

    /// <summary>
    /// Gets the time that half of the people are estimated to go past, or NaN if the curve never falls to one half.
    /// </summary>
    /// <remarks>
    /// This is the first time at which the curve is below one half. If the curve is exactly one half from one event time
    /// until the next, it is the middle of the two, as in R. So it equals the ordinary median if everyone had an event.
    /// If the curve ends at exactly one half, it is the time at which the curve reached that.
    /// </remarks>
    public double Median { get; }

    /// <summary>Estimates the curve by the method of Kaplan and Meier.</summary>
    /// <remarks>
    /// At each event time, the curve is multiplied by the share of the people at risk who had no event then. People who
    /// were last seen before that time are no longer at risk. Someone last seen at exactly the time of an event is. See
    /// <see href="https://doi.org/10.1080/01621459.1958.10501452">Kaplan and Meier (1958)</see>.
    /// </remarks>
    /// <param name="times">
    /// For each person, the time of the event or the time when they were last seen without one. All times start from zero
    /// for that person, such as their enrollment. They can be in any order.
    /// </param>
    /// <param name="hadEvent">
    /// For each person in the same order, whether the event happened at that time. False means that they were last seen
    /// without one.
    /// </param>
    /// <exception cref="EmptySequenceException">There are no people.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The lengths differ, or a time is negative, missing or infinite.
    /// </exception>
    public static SurvivalCurve KaplanMeier<T>(ReadOnlySpan<T> times, ReadOnlySpan<bool> hadEvent)
        where T : struct, INumberBase<T>
    {
        using var timeBuffer = new PooledBuffer<double>(times.Length);
        using var eventBuffer = new PooledBuffer<bool>(times.Length);
        var sorted = timeBuffer.Values;
        var events = eventBuffer.Values;
        CopyTimes(times, hadEvent, sorted);
        hadEvent.CopyTo(events);
        sorted.Sort(events);
        return new SurvivalCurve(sorted, events);
    }

    /// <summary>Returns the estimated chance of going past a time without an event.</summary>
    /// <param name="time">The time, which need not be one at which an event happened.</param>
    /// <returns>
    /// The height of the curve, which is one before the first event. After <see cref="LastTime"/> it is NaN, because
    /// nobody was followed for so long, unless the curve has already reached zero.
    /// </returns>
    public double SurvivalProbability(double time)
    {
        if (double.IsNaN(time))
        {
            return double.NaN;
        }

        var index = _times.AsSpan().BinarySearch(time);
        if (index < 0)
        {
            // The last event before the time.
            index = ~index - 1;
        }

        var probability = index < 0 ? 1.0 : _probabilities[index];
        return time > LastTime && probability > 0.0 ? double.NaN : probability;
    }

    // Checks the arguments and converts the times. Both are parameters with these names in the callers.
    internal static void CopyTimes<T>(ReadOnlySpan<T> times, ReadOnlySpan<bool> hadEvent, Span<double> destination)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(times);
        if (hadEvent.Length != times.Length)
        {
            throw new NumericsArgumentException("Say for each time whether the event happened.", nameof(hadEvent));
        }

        for (var i = 0; i < times.Length; i++)
        {
            var time = NumericsNumberHelper.ConvertInputChecked<T, double>(times[i]);
            if (!double.IsFinite(time) || time < 0.0)
            {
                throw new NumericsArgumentException(
                    $"Every time must be zero or more, and finite. The one at position {i} is not.", nameof(times));
            }

            // Adding zero turns negative zero into zero.
            destination[i] = time + 0.0;
        }
    }

    internal static int EndOfTie(ReadOnlySpan<double> sorted, int start)
    {
        var end = start + 1;
        while (end < sorted.Length && sorted[end] == sorted[start])
        {
            end++;
        }

        return end;
    }

    private static int CountEventTimes(ReadOnlySpan<double> sorted, ReadOnlySpan<bool> hadEvent)
    {
        var count = 0;
        var start = 0;
        while (start < sorted.Length)
        {
            var end = EndOfTie(sorted, start);
            count += hadEvent[start..end].Contains(true) ? 1 : 0;
            start = end;
        }

        return count;
    }

    private double FindMedian(int runs)
    {
        // Each run rounds twice, by at most half a unit in the last place each time. So a stored height this close to one
        // half can be on either side of it, and only the exact height tells.
        var tolerance = Math.ScaleB(runs, -52);
        for (var i = 0; i < _times.Length; i++)
        {
            var distance = _probabilities[i] - 0.5;
            var side = Math.Abs(distance) <= tolerance ? CompareWithOneHalf(i) : Math.Sign(distance);
            if (side < 0)
            {
                return _times[i];
            }

            if (side == 0)
            {
                return i + 1 < _times.Length ? _times[i] + ((_times[i + 1] - _times[i]) / 2.0) : _times[i];
            }
        }

        return double.NaN;
    }

    // The height after a step is the product of (at risk - events) / at risk. Until someone leaves early, each of these
    // cancels the next, so only the first and last number of each run matter.
    private int CompareWithOneHalf(int step)
    {
        var numerator = new List<int> { 2 };
        var denominator = new List<int> { _atRisk[0] };
        for (var i = 0; i < step; i++)
        {
            var left = _atRisk[i] - _events[i];
            if (left != _atRisk[i + 1])
            {
                numerator.Add(left);
                denominator.Add(_atRisk[i + 1]);
            }
        }

        numerator.Add(_atRisk[step] - _events[step]);
        return Multiply(CollectionsMarshal.AsSpan(numerator)).CompareTo(Multiply(CollectionsMarshal.AsSpan(denominator)));

        // Halving keeps the two factors about equally long, which is much faster than one number at a time.
        static BigInteger Multiply(ReadOnlySpan<int> factors) => factors.Length == 1
            ? factors[0]
            : Multiply(factors[..(factors.Length / 2)]) * Multiply(factors[(factors.Length / 2)..]);
    }
}
