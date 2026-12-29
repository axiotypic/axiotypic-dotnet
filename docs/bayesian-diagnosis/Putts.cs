// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace DiagnosisTrial;

/// <summary>How many putts golfers tried and holed from each distance.</summary>
internal sealed record Putts(double[] Feet, int[] Tries, int[] Holed)
{
    /// <summary>The distance in feet by which the center of the ball can miss the center of the hole.</summary>
    internal const double Gap = (4.25 - 1.68) / 24;

    internal double[] Shares => [.. Holed.Zip(Tries, (y, n) => (double)y / n)];

    // About as many putts as the smaller published dataset. The golfer controls the angle alone.
    internal static Putts Few(int seed) => Simulated(seed, [.. Enumerable.Range(2, 19).Select(x => (double)x)], x => (int)(3000 / x), 0.0267, 0);

    // Distances and tries near those of the larger dataset. The golfer controls the angle and the distance.
    internal static Putts Many(int seed) => Simulated(seed, [0.3, .. Enumerable.Range(1, 14).Select(x => (double)x), .. Enumerable.Range(3, 13).Select(x => 5.0 * x)],
        x => (int)(200_000 / (1 + x * x / 8)), 0.0178, 0.08);

    /// <summary>The larger published dataset, if the command names a copy.</summary>
    internal static Putts? Published { get; set; }

    // Lines of distance, tries and successes, as in golf_data_new.txt. Skips the lines that hold names.
    internal static Putts Read(string path)
    {
        var rows = File.ReadLines(path).Where(line => line.Length > 0 && char.IsDigit(line[0])).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        return new([.. rows.Select(row => double.Parse(row[0], CultureInfo.InvariantCulture))],
            [.. rows.Select(row => int.Parse(row[1], CultureInfo.InvariantCulture))], [.. rows.Select(row => int.Parse(row[2], CultureInfo.InvariantCulture))]);
    }

    internal static Putts Simulated(int seed, double[] feet, Func<double, int> tries, double angle, double distance) =>
        new Putts(feet, [.. feet.Select(tries)], []).Again(seed, angle, distance);

    /// <summary>The same distances and tries, with new successes.</summary>
    internal Putts Again(int seed, double angle, double distance)
    {
        var r = new Philox((ulong)(9_500_000 + seed));
        var normal = NormalDistribution.Standard;
        return this with
        {
            Holed = [.. Feet.Zip(Tries, (x, n) =>
            {
                var p = normal.ProbabilityBetween(-Math.Asin(Gap / x) / angle, Math.Asin(Gap / x) / angle)
                    * (distance > 0 ? normal.ProbabilityBetween(-1 / ((x + 1) * distance), 2 / ((x + 1) * distance)) : 1);
                return (int)new BinomialDistribution(n, p).Sample(r);
            })],
        };
    }
}
