// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

/// <summary>
/// Simultaneous limits for the rank curves of several samples, estimated by simulation under a common distribution.
/// </summary>
/// <remarks>
/// <para>
/// Rank all the values together. If the samples share a distribution, the ranks of each one spread evenly, so its
/// cumulative curve stays close to a straight line. The band shows how far the curves stray by chance. It allows for
/// looking at every sample and at every point at once. The samples can be the chains of a sampler.
/// </para>
/// <para>
/// The band assumes that the values of a sample are independent. Successive draws of a chain usually are not, and then
/// good chains leave the band too often. Keep only every kth draw, so that those left are nearly independent.
/// Do not use the band for leave-one-out PIT values, which depend on each other. <see cref="UniformityTest"/> tests them.
/// </para>
/// <para>
/// This is the simulation method for several samples of
/// <see href="https://doi.org/10.1007/s11222-022-10090-6">Säilynoja et al. (2022)</see>.
/// </para>
/// </remarks>
public sealed class RankBand
{
    private const int DefaultIterations = 10_000;
    private const int MostDefaultPoints = 1_000;

    // Two tails that are equal by symmetry can differ in their last digits. Both limits must treat them alike.
    private const double Slack = 1.0 - 1e-9;

    private readonly int[] _ranks;
    private readonly int[] _lowest;
    private readonly int[] _highest;
    private readonly double[] _points;
    private readonly double[] _lower;
    private readonly double[] _upper;

    private RankBand(int sampleCount, int sampleSize, double level, int[] ranks, int[] lowest, int[] highest)
    {
        SampleCount = sampleCount;
        SampleSize = sampleSize;
        Level = level;
        _ranks = ranks;
        _lowest = lowest;
        _highest = highest;
        var total = (double)sampleCount * sampleSize;
        _points = Array.ConvertAll(ranks, rank => rank / total);
        _lower = Array.ConvertAll(lowest, count => (double)count / sampleSize);
        _upper = Array.ConvertAll(highest, count => (double)count / sampleSize);
    }

    /// <summary>Gets the number of samples.</summary>
    public int SampleCount { get; }

    /// <summary>Gets the number of values in each sample.</summary>
    public int SampleSize { get; }

    /// <summary>Gets the target probability that the band holds every curve, such as 0.95.</summary>
    public double Level { get; }

    /// <summary>
    /// Gets where the band is known, as shares of all the values in increasing order. The last one is 1. Between two points
    /// a curve can leave the band unseen.
    /// </summary>
    public ReadOnlySpan<double> Points => _points;

    /// <summary>Gets the lower limit at each point. A curve that touches it is inside.</summary>
    public ReadOnlySpan<double> Lower => _lower;

    /// <summary>Gets the upper limit at each point. A curve that touches it is inside.</summary>
    public ReadOnlySpan<double> Upper => _upper;

    /// <summary>Finds the band for a number of samples of the same size, by simulating samples that share a distribution.</summary>
    /// <remarks>
    /// One band serves every quantity of a model with the same sample sizes. Each iteration shuffles all the values
    /// and checks every sample at each point. The band holds at least the requested share of the simulated sets.
    /// The curves move in steps, so it can hold more. The standard error is about <c>√(level (1 - level) / iterations)</c>,
    /// which is 0.002 for the defaults.
    /// </remarks>
    /// <param name="sampleCount">The number of samples, at least two.</param>
    /// <param name="sampleSize">The number of values in each sample.</param>
    /// <param name="rng">The generator that simulates the samples.</param>
    /// <param name="level">The probability that the band holds every curve, between 0 and 1.</param>
    /// <param name="pointCount">
    /// The number of points, spaced evenly, from two to the number of values in all samples. The default is
    /// <paramref name="sampleSize"/>, but at least two and at most 1,000.
    /// </param>
    /// <param name="iterations">
    /// The number of simulated sets of samples, from 1 to <see cref="Array.MaxLength"/>.
    /// Use many times <c>1 / (1 - level)</c>. With fewer than that, the band only
    /// just holds the most extreme simulated set, and good samples leave it more often than the level says.
    /// </param>
    /// <param name="cancellationToken">Stops the calculation between sets.</param>
    /// <exception cref="ArgumentNullException">The generator is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is outside its range, or an array cannot hold all the values
    /// or a height for every sample at every point.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static RankBand Create(
        int sampleCount,
        int sampleSize,
        IRandomSource rng,
        double level = 0.95,
        int? pointCount = null,
        int iterations = DefaultIterations,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleCount, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sampleSize, Array.MaxLength / sampleCount);
        if (!(level > 0.0 && level < 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be between 0 and 1.");
        }

        var total = sampleCount * sampleSize;
        var points = pointCount ?? Math.Clamp(sampleSize, 2, MostDefaultPoints);
        if (points < 2 || points > total)
        {
            throw new ArgumentOutOfRangeException(nameof(pointCount), points,
                "The number of points must be from two to the number of values in all samples.");
        }

        // Compare keeps the height of every curve at every point in one array.
        if (points > Array.MaxLength / sampleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pointCount), points,
                "The number of points times the number of samples is more than an array can hold.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, Array.MaxLength);
        cancellationToken.ThrowIfCancellationRequested();

        var ranks = new int[points];
        var tails = new CountTails[points];
        for (var i = 0; i < points; i++)
        {
            ranks[i] = (int)((i + 1L) * total / points);
            tails[i] = new CountTails(sampleSize, total, ranks[i]);
        }

        // For each set, find the smallest tail that any of its curves reaches. The band that just holds the set leaves out
        // everything with a smaller tail.
        var smallest = new double[iterations];
        var owners = new int[total];
        for (var i = 0; i < total; i++)
        {
            owners[i] = i / sampleSize;
        }

        var counts = new int[sampleCount];
        for (var i = 0; i < iterations; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rng.Shuffle(owners.AsSpan());
            smallest[i] = GetSmallestTail(owners, counts, ranks, tails);
        }

        // Start with the nearest whole number of sets. Compare its share directly, because the product
        // can round to a whole number even when that many sets fall just short of the requested level.
        Array.Sort(smallest);
        var held = (int)Math.Round(level * iterations);
        if ((double)held / iterations < level)
        {
            held++;
        }

        var limit = Slack * smallest[iterations - held];
        var lowest = new int[points];
        var highest = new int[points];
        for (var i = 0; i < points; i++)
        {
            (lowest[i], highest[i]) = tails[i].GetRange(limit);
        }

        return new RankBand(sampleCount, sampleSize, level, ranks, lowest, highest);
    }

    /// <summary>Ranks the values of the samples together, and compares the curve of each sample with the band.</summary>
    /// <param name="values">
    /// The values, one whole sample after another. Each sample has <see cref="SampleSize"/> of them. They stay in their
    /// order.
    /// </param>
    /// <param name="rng">The generator that puts equal values in a random order. If no two are equal, it is not used.</param>
    /// <exception cref="ArgumentNullException">The generator is null.</exception>
    /// <exception cref="NumericsArgumentException">
    /// The number of values is not <see cref="SampleCount"/> times <see cref="SampleSize"/>, or a value is missing.
    /// </exception>
    public RankCurves Compare(ReadOnlySpan<double> values, IRandomSource rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var total = SampleCount * SampleSize;
        if (values.Length != total)
        {
            throw new NumericsArgumentException(
                $"Expected {SampleCount} samples of {SampleSize} values, but there are {values.Length} values.", nameof(values));
        }

        using var sortedBuffer = new PooledBuffer<double>(total);
        using var ownerBuffer = new PooledBuffer<int>(total);
        var sorted = sortedBuffer.Values;
        var owners = ownerBuffer.Values;
        for (var i = 0; i < total; i++)
        {
            if (double.IsNaN(values[i]))
            {
                throw new NumericsArgumentException("A missing value has no rank.", nameof(values));
            }

            sorted[i] = values[i];
            owners[i] = i / SampleSize;
        }

        sorted.Sort(owners);

        // If the samples share a distribution, every order of the equal values is as likely as any other. A fixed order
        // would favor one sample.
        for (var start = 0; start < total;)
        {
            var end = start + 1;
            while (end < total && sorted[end] == sorted[start])
            {
                end++;
            }

            if (end - start > 1)
            {
                rng.Shuffle(owners[start..end]);
            }

            start = end;
        }

        var heights = new double[SampleCount * _ranks.Length];
        var isInside = new bool[SampleCount];
        Array.Fill(isInside, true);
        var counts = new int[SampleCount];
        var next = 0;
        for (var i = 0; i < _ranks.Length; i++)
        {
            for (; next < _ranks[i]; next++)
            {
                counts[owners[next]]++;
            }

            for (var sample = 0; sample < counts.Length; sample++)
            {
                heights[(sample * _ranks.Length) + i] = (double)counts[sample] / SampleSize;
                isInside[sample] &= counts[sample] >= _lowest[i] && counts[sample] <= _highest[i];
            }
        }

        return new RankCurves(this, heights, isInside);
    }

    private static double GetSmallestTail(
        ReadOnlySpan<int> owners, Span<int> counts, ReadOnlySpan<int> ranks, ReadOnlySpan<CountTails> tails)
    {
        counts.Clear();
        var smallest = 1.0;
        var next = 0;

        // At the last point every curve is at 1.
        for (var i = 0; i < ranks.Length - 1; i++)
        {
            foreach (var owner in owners[next..ranks[i]])
            {
                counts[owner]++;
            }

            next = ranks[i];
            foreach (var count in counts)
            {
                smallest = Math.Min(smallest, tails[i].GetSmaller(count));
            }
        }

        return smallest;
    }

    /// <summary>
    /// How likely a sample is to hold so few or so many of the smallest values. The number that it holds has a
    /// hypergeometric distribution.
    /// </summary>
    private readonly struct CountTails
    {
        // Omit counts whose probability is less than this fraction of the peak. Treat their tails as zero.
        private const double SmallestWeight = 1e-25;

        private readonly int _least;
        private readonly int _most;
        private readonly int _first;
        private readonly double[] _smaller;

        public CountTails(int sampleSize, int total, int rank)
        {
            var others = total - sampleSize;
            _least = Math.Max(0, rank - others);
            _most = Math.Min(sampleSize, rank);
            var likeliest = Math.Clamp((int)((rank + 1.0) * (sampleSize + 1.0) / (total + 2.0)), _least, _most);

            // Work out from the likeliest count, so that no weight is above about 1.
            var below = new List<double>();
            var weight = 1.0;
            for (var count = likeliest; count > _least; count--)
            {
                weight *= (double)count / (sampleSize - count + 1.0) * ((others - rank + (double)count) / (rank - count + 1.0));
                if (weight < SmallestWeight)
                {
                    break;
                }

                below.Add(weight);
            }

            var weights = new List<double>(below.Count + 1);
            for (var i = below.Count - 1; i >= 0; i--)
            {
                weights.Add(below[i]);
            }

            weights.Add(1.0);
            weight = 1.0;
            for (var count = likeliest; count < _most; count++)
            {
                weight *= (sampleSize - (double)count) / (count + 1.0) * ((rank - (double)count) / (others - rank + count + 1.0));
                if (weight < SmallestWeight)
                {
                    break;
                }

                weights.Add(weight);
            }

            // Add each tail from its far end, where the weights are smallest.
            _first = likeliest - below.Count;
            _smaller = new double[weights.Count];
            var sum = 0.0;
            for (var i = 0; i < _smaller.Length; i++)
            {
                sum += weights[i];
                _smaller[i] = sum;
            }

            var whole = sum;
            sum = 0.0;
            for (var i = _smaller.Length - 1; i >= 0; i--)
            {
                sum += weights[i];
                _smaller[i] = Math.Min(_smaller[i], sum) / whole;
            }
        }

        /// <summary>Gets the smaller of the probabilities of at most and of at least this count.</summary>
        public double GetSmaller(int count)
        {
            var index = count - _first;
            return (uint)index < (uint)_smaller.Length ? _smaller[index] : 0.0;
        }

        /// <summary>Gets the least and the greatest count for which neither probability is below a limit.</summary>
        public (int Lowest, int Highest) GetRange(double limit)
        {
            // A simulated count outside the table can set the limit to zero. Then every feasible count qualifies.
            if (limit == 0.0)
            {
                return (_least, _most);
            }

            // A simulated curve reached the limit without going below it, so at least one count satisfies this.
            var low = 0;
            while (_smaller[low] < limit)
            {
                low++;
            }

            var high = _smaller.Length - 1;
            while (_smaller[high] < limit)
            {
                high--;
            }

            return (_first + low, _first + high);
        }
    }
}
