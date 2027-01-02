// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Where one chain of a fit spent most of its time. It can show that a later fit never reached that region.</summary>
/// <param name="LogDensity">The median log density of the draws.</param>
/// <param name="Bulk">For each quantity, the values with a tenth of the draws below the first and above the second.</param>
internal sealed record ChainRegion(double LogDensity, (double Low, double High)[] Bulk)
{
    // In trials, a sound fit left at most 2% of the draws of an earlier chain beyond either end of its range. A fit that missed a
    // region left nearly all of them.
    private const double Tail = 0.1;

    internal static ChainRegion[] Find(Posterior fit)
    {
        var tail = (int)(Tail * fit.Draws);
        var regions = new ChainRegion[fit.Chains];
        for (var chain = 0; chain < regions.Length; chain++)
        {
            double[] densities = [.. fit.Statistics(chain).ToArray().Select(draw => draw.LogDensity)];
            Array.Sort(densities);
            regions[chain] = new(densities[densities.Length / 2], new (double, double)[fit.Quantities.Count]);
        }

        for (var i = 0; i < fit.Quantities.Count; i++)
        {
            foreach (var (chain, values) in fit.Quantities[i].ToChainArrays().Index())
            {
                Array.Sort(values);
                regions[chain].Bulk[i] = (values[tail], values[^(tail + 1)]);
            }
        }

        return regions;
    }

    /// <summary>Says whether a fit missed a region that one of these chains found.</summary>
    /// <remarks>
    /// A chain that never reached the posterior can also lie outside the range of a sound fit. Its log density is below that of every
    /// draw there, and so it does not count. The comparison takes one quantity at a time. So it does not see a region that lies within
    /// the range of every quantity of the fit, such as a ring inside another.
    /// </remarks>
    internal static bool IsMissed(Posterior fit, IEnumerable<ChainRegion> earlier)
    {
        var lowest = Enumerable.Range(0, fit.Chains).Min(chain => fit.Statistics(chain).ToArray().Min(draw => draw.LogDensity));
        ChainRegion[] regions = [.. earlier.Where(region => region.LogDensity >= lowest)];
        return regions.Length > 0 && fit.Quantities.Index().Any(entry =>
        {
            var values = entry.Item.ToArray();
            var (low, high) = (values.Min(), values.Max());
            return Array.Exists(regions, region => region.Bulk[entry.Index].Low < low || region.Bulk[entry.Index].High > high);
        });
    }
}
